//! Scales images with the Lanczos filter, row by row.
//!
//! The `image` crate applies the filter to all columns first and keeps the result in memory: the width
//! of the source times the height of the target, at 16 bytes per pixel. For an image of 12,000 × 12,000
//! pixels scaled down to 2,560 × 2,560, these are 491 MB in addition to its pixels, more than a small
//! computer can spare. Yet, a row of the target depends only on the few rows of the source around it.
//! Therefore, this package takes one row of the source after another and only keeps the sums of the
//! target rows which are still open, no more than [`MAX_OPEN_ROWS`] at a time. It also is about four
//! times as fast, since it goes through the memory in order.
//!
//! An image may also grow, as it does in the `image` crate. AI Studio only needs that for a single
//! pixel: a decoder which scales an image down on its own may round its shorter edge down, where we
//! round it up.
//!
//! [`scale`] takes an image which is in memory already. [`ImageScaler`] takes the rows of an image from its
//! decoder instead, so the image never has to be in memory as a whole.
//!
//! The formulas and the order of all additions are those of the `image` crate, so both return exactly
//! the same pixels. The tests compare them.
//!
//! This is a package of its own for one reason: a development build optimizes packages the runtime
//! depends on, when `Cargo.toml` says so, but never the code of the runtime itself. Without that,
//! scaling a photo down would take seconds there.

mod image_scaler;

use std::collections::VecDeque;
use std::f32::consts::PI;

use image::{DynamicImage, ImageBuffer, Pixel};

pub use image_scaler::{ByteOrder, ImageScaler, row_bytes};

/// How far the Lanczos filter reaches to each side, in pixels of the target.
const FILTER_REACH: f32 = 3.0;

/// The most target rows which are open at the same time, unless the image grows.
///
/// The windows of neighboring target rows start one step apart, and each is a little more than six
/// steps long, so a source row lies in seven of them at most. One more covers the rounding of the
/// floating-point numbers.
const MAX_OPEN_ROWS: u64 = 8;

/// A kind of number a pixel consists of.
pub trait Sample: Copy {
    /// The sample as the number the filter calculates with.
    fn to_sum(self) -> f32;

    /// The sample for a result of the filter, which may lie outside the range of the samples.
    fn from_sum(sum: f32) -> Self;
}

impl Sample for u8 {
    fn to_sum(self) -> f32 {
        f32::from(self)
    }

    fn from_sum(sum: f32) -> Self {
        sum.clamp(0.0, 255.0).round() as Self
    }
}

impl Sample for u16 {
    fn to_sum(self) -> f32 {
        f32::from(self)
    }

    fn from_sum(sum: f32) -> Self {
        sum.clamp(0.0, 65_535.0).round() as Self
    }
}

impl Sample for f32 {
    fn to_sum(self) -> f32 {
        self
    }

    fn from_sum(sum: f32) -> Self {
        sum.clamp(0.0, 1.0)
    }
}

/// The source pixels one target pixel depends on in one direction, and how much each of them counts.
struct Window {
    first: u32,
    weights: Vec<f32>,
}

impl Window {
    /// The window of the target pixel at the given position.
    fn new(position: u32, source_length: u32, target_length: u32) -> Self {
        let ratio = source_length as f32 / target_length as f32;

        //
        // When the image grows, the filter still has to reach some source pixels:
        //
        let filter_scale = ratio.max(1.0);
        let reach = FILTER_REACH * filter_scale;

        //
        // The center of the target pixel, measured in source pixels:
        //
        let center = (position as f32 + 0.5) * ratio;
        let first = ((center - reach).floor() as i64).clamp(0, i64::from(source_length) - 1);
        let end = ((center + reach).ceil() as i64).clamp(first + 1, i64::from(source_length));

        //
        // From here on, a whole number stands for the center of a source pixel instead of its edge:
        //
        let center = center - 0.5;
        let mut weights: Vec<f32> = (first..end).map(|pixel| lanczos((pixel as f32 - center) / filter_scale)).collect();
        let sum: f32 = weights.iter().sum();
        for weight in &mut weights {
            *weight /= sum;
        }

        Self { first: first as u32, weights }
    }

    /// The first source pixel behind the window.
    fn end(&self) -> u32 {
        self.first + self.weights.len() as u32
    }

    /// The most source pixels a window can have.
    fn max_length(source_length: u32, target_length: u32) -> u64 {
        let reach_on_both_sides = (u64::from(source_length) * 6).div_ceil(u64::from(target_length.max(1))).max(6);
        (reach_on_both_sides + 2).min(u64::from(source_length))
    }
}

/// The Lanczos filter.
fn lanczos(distance: f32) -> f32 {
    if distance.abs() < FILTER_REACH {
        sinc(distance) * sinc(distance / FILTER_REACH)
    } else {
        0.0
    }
}

fn sinc(value: f32) -> f32 {
    let angle = value * PI;
    if value == 0.0 { 1.0 } else { angle.sin() / angle }
}

/// A target row which still lacks some of its source rows.
struct OpenRow {
    window: Window,

    /// The weighted sums of the source rows so far, as wide as the source.
    sums: Vec<f32>,
}

/// Scales an image whose rows arrive one after another.
///
/// The image never has to be in memory as a whole. `CHANNELS` is the number of samples per pixel, e.g.,
/// three for RGB.
pub struct RowScaler<S, const CHANNELS: usize> {
    source_width: u32,
    source_height: u32,
    target_height: u32,

    /// The windows of all target columns.
    columns: Vec<Window>,

    /// The target rows which got at least one of their source rows, but not yet all of them.
    open_rows: VecDeque<OpenRow>,

    /// The window of the target row which opens next, or `None` once all of them did.
    next_window: Option<Window>,
    next_target_row: u32,
    next_source_row: u32,

    /// Buffers of target rows which are complete, ready to be used again.
    spare_sums: Vec<Vec<f32>>,

    /// The samples of all target rows which are complete.
    scaled: Vec<S>,
}

impl<S: Sample, const CHANNELS: usize> RowScaler<S, CHANNELS> {
    /// Prepares scaling an image.
    ///
    /// # Panics
    ///
    /// When the source has no pixels.
    pub fn new((source_width, source_height): (u32, u32), (target_width, target_height): (u32, u32)) -> Self {
        assert!(source_width > 0 && source_height > 0, "An image without pixels cannot be scaled.");

        Self {
            source_width,
            source_height,
            target_height,
            columns: (0..target_width).map(|column| Window::new(column, source_width, target_width)).collect(),
            open_rows: VecDeque::new(),
            next_window: (target_height > 0).then(|| Window::new(0, source_height, target_height)),
            next_target_row: 0,
            next_source_row: 0,
            spare_sums: Vec::new(),
            scaled: Vec::with_capacity(target_width as usize * target_height as usize * CHANNELS),
        }
    }

    /// Takes the next row of the source.
    ///
    /// # Panics
    ///
    /// When the row does not have as many samples as a row of the source, or when the source has no
    /// further row.
    pub fn push_row(&mut self, row: &[S]) {
        assert_eq!(row.len(), self.source_width as usize * CHANNELS, "The row does not fit the width of the source.");
        assert!(self.next_source_row < self.source_height, "The source has no further row.");

        self.open_rows_starting_here();
        for open_row in &mut self.open_rows {
            let weight = open_row.window.weights[(self.next_source_row - open_row.window.first) as usize];
            for (sum, sample) in open_row.sums.iter_mut().zip(row) {
                *sum += sample.to_sum() * weight;
            }
        }

        self.next_source_row += 1;

        //
        // The windows end in the order of the target rows, so the oldest row is always the first one
        // to be complete:
        //
        while let Some(complete) = self.open_rows.pop_front_if(|row| row.window.end() <= self.next_source_row) {
            self.finish_row(&complete.sums);
            self.spare_sums.push(complete.sums);
        }
    }

    /// The samples of the scaled image. They are complete once all rows of the source were taken.
    pub fn into_samples(self) -> Vec<S> {
        self.scaled
    }

    /// Opens all target rows whose window starts at the next row of the source.
    fn open_rows_starting_here(&mut self) {
        while let Some(window) = self.next_window.take_if(|window| window.first == self.next_source_row) {
            let mut sums = self.spare_sums.pop().unwrap_or_default();
            sums.clear();
            sums.resize(self.source_width as usize * CHANNELS, 0.0);
            self.open_rows.push_back(OpenRow { window, sums });

            self.next_target_row += 1;
            if self.next_target_row < self.target_height {
                self.next_window = Some(Window::new(self.next_target_row, self.source_height, self.target_height));
            }
        }
    }

    /// Scales a target row, which is still as wide as the source, to its final width.
    fn finish_row(&mut self, sums: &[f32]) {
        let (pixels, _) = sums.as_chunks::<CHANNELS>();
        for column in &self.columns {
            let mut scaled = [0.0; CHANNELS];
            for (pixel, weight) in pixels[column.first as usize..].iter().zip(&column.weights) {
                for (sum, sample) in scaled.iter_mut().zip(pixel) {
                    *sum += sample * weight;
                }
            }

            self.scaled.extend(scaled.map(S::from_sum));
        }
    }
}

/// How many bytes scaling an image takes up at most, in addition to the source and the target.
///
/// `channels` is the number of samples per pixel, whose size does not matter.
pub fn working_bytes(channels: u8, (source_width, source_height): (u32, u32), (target_width, target_height): (u32, u32)) -> u64 {
    //
    // When the image grows, the windows of neighboring target rows start less than one source row
    // apart, while each still is about seven source rows long:
    //
    let open_rows = if target_height <= source_height {
        MAX_OPEN_ROWS
    } else {
        (u64::from(target_height) * 7).div_ceil(u64::from(source_height.max(1))) + 1
    };

    let open_rows = open_rows.min(u64::from(target_height));
    let sums = open_rows.saturating_mul(u64::from(source_width) * u64::from(channels));
    let column_weights = u64::from(target_width).saturating_mul(Window::max_length(source_width, target_width));

    //
    // One more window than open rows: the one of the target row which opens next.
    //
    let row_weights = (open_rows + 1).saturating_mul(Window::max_length(source_height, target_height));
    sums.saturating_add(column_weights).saturating_add(row_weights).saturating_mul(size_of::<f32>() as u64)
}

/// Scales an image to exactly the given dimensions, with the Lanczos filter.
///
/// The result has the same pixels as [`DynamicImage::resize_exact`] returns, but takes up far less
/// memory, see [`working_bytes`]. An image which has the given dimensions already comes back as it is.
///
/// # Panics
///
/// When the image has no pixels.
pub fn scale(image: DynamicImage, width: u32, height: u32) -> DynamicImage {
    if (image.width(), image.height()) == (width, height) {
        return image;
    }

    let color_space = image.color_space();
    let mut scaled = match &image {
        DynamicImage::ImageLuma8(source) => DynamicImage::ImageLuma8(scale_buffer::<_, _, 1>(source, width, height)),
        DynamicImage::ImageLumaA8(source) => DynamicImage::ImageLumaA8(scale_buffer::<_, _, 2>(source, width, height)),
        DynamicImage::ImageRgb8(source) => DynamicImage::ImageRgb8(scale_buffer::<_, _, 3>(source, width, height)),
        DynamicImage::ImageRgba8(source) => DynamicImage::ImageRgba8(scale_buffer::<_, _, 4>(source, width, height)),
        DynamicImage::ImageLuma16(source) => DynamicImage::ImageLuma16(scale_buffer::<_, _, 1>(source, width, height)),
        DynamicImage::ImageLumaA16(source) => DynamicImage::ImageLumaA16(scale_buffer::<_, _, 2>(source, width, height)),
        DynamicImage::ImageRgb16(source) => DynamicImage::ImageRgb16(scale_buffer::<_, _, 3>(source, width, height)),
        DynamicImage::ImageRgba16(source) => DynamicImage::ImageRgba16(scale_buffer::<_, _, 4>(source, width, height)),
        DynamicImage::ImageRgb32F(source) => DynamicImage::ImageRgb32F(scale_buffer::<_, _, 3>(source, width, height)),
        DynamicImage::ImageRgba32F(source) => DynamicImage::ImageRgba32F(scale_buffer::<_, _, 4>(source, width, height)),

        //
        // The image crate may add further kinds of pixels. Until they get a line above, it scales
        // them itself, which gives the same result but takes up more memory:
        //
        other => other.resize_exact(width, height, image::imageops::FilterType::Lanczos3),
    };

    scaled.set_color_space(color_space).expect("The color space comes from an image, so an image can have it.");
    scaled
}

/// Scales the pixels of an image. `CHANNELS` has to be the number of samples per pixel.
fn scale_buffer<P, S, const CHANNELS: usize>(source: &ImageBuffer<P, Vec<S>>, width: u32, height: u32) -> ImageBuffer<P, Vec<S>>
where
    P: Pixel<Subpixel = S>,
    S: Sample + image::Primitive,
{
    let mut scaler = RowScaler::<S, CHANNELS>::new(source.dimensions(), (width, height));
    for row in source.as_raw().chunks_exact(source.width() as usize * CHANNELS).take(source.height() as usize) {
        scaler.push_row(row);
    }

    ImageBuffer::from_raw(width, height, scaler.into_samples()).expect("Every target row is complete once all source rows were taken.")
}

#[cfg(test)]
mod tests {
    use super::*;
    use image::imageops::FilterType;
    use image::metadata::Cicp;
    use image::{Rgba, RgbaImage};

    /// Numbers which look random but are the same on every run.
    pub(crate) struct Numbers(pub(crate) u32);

    impl Numbers {
        /// The next number from zero up to, but not including, the given end.
        fn below(&mut self, end: u32) -> u32 {
            self.0 = self.0.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
            (self.0 >> 8) % end
        }

        /// The next number from one up to and including the given one.
        fn up_to(&mut self, last: u32) -> u32 {
            self.below(last) + 1
        }
    }

    /// The same noise as an image of every kind. One channel only has the darkest and the brightest
    /// value, since the filter overshoots most between them.
    pub(crate) fn noise_of_every_kind(numbers: &mut Numbers, width: u32, height: u32) -> [DynamicImage; 10] {
        let noise = DynamicImage::ImageRgba8(RgbaImage::from_fn(width, height, |_, _| {
            Rgba([numbers.below(256) as u8, numbers.below(256) as u8, numbers.below(2) as u8 * u8::MAX, numbers.below(256) as u8])
        }));

        [
            noise.to_luma8().into(),
            noise.to_luma_alpha8().into(),
            noise.to_rgb8().into(),
            noise.to_luma16().into(),
            noise.to_luma_alpha16().into(),
            noise.to_rgb16().into(),
            noise.to_rgba16().into(),
            noise.to_rgb32f().into(),
            noise.to_rgba32f().into(),
            noise,
        ]
    }

    /// Compares every kind of image at the given size with what the image crate returns.
    fn assert_same_pixels_as_the_image_crate(numbers: &mut Numbers, (width, height): (u32, u32), (target_width, target_height): (u32, u32)) {
        for image in noise_of_every_kind(numbers, width, height) {
            let color = image.color();
            let expected = image.resize_exact(target_width, target_height, FilterType::Lanczos3);
            let scaled = scale(image, target_width, target_height);
            assert!(scaled == expected, "{color:?}, {width} x {height} to {target_width} x {target_height}");
        }
    }

    #[test]
    fn returns_the_same_pixels_as_the_image_crate() {
        let mut numbers = Numbers(7);
        for _ in 0..60 {
            let source = (numbers.up_to(400), numbers.up_to(400));
            let target = (numbers.up_to(source.0), numbers.up_to(source.1));
            assert_same_pixels_as_the_image_crate(&mut numbers, source, target);
        }
    }

    #[test]
    fn returns_the_same_pixels_as_the_image_crate_for_unusual_sizes() {
        let mut numbers = Numbers(11);
        for (source, target) in [
            ((1, 1), (1, 1)),
            ((1, 900), (1, 7)),
            ((900, 1), (7, 1)),
            ((9_000, 3), (2_560, 1)),
            ((3, 9_000), (1, 2_560)),
            ((9_000, 3), (1, 3)),
            ((257, 101), (256, 101)),
            ((257, 101), (257, 100)),
            ((256, 100), (255, 99)),
            ((640, 480), (1, 1)),
        ] {
            assert_same_pixels_as_the_image_crate(&mut numbers, source, target);
        }
    }

    #[test]
    fn keeps_the_color_space() {
        let mut image = DynamicImage::new_rgb8(40, 30);
        image.set_color_space(Cicp::DISPLAY_P3).unwrap();
        assert_eq!(scale(image, 20, 15).color_space(), Cicp::DISPLAY_P3);
    }

    #[test]
    fn returns_an_image_of_the_right_size_as_it_is() {
        let image = DynamicImage::new_rgb8(40, 30);
        let pixels = image.as_bytes().as_ptr();
        assert_eq!(scale(image, 40, 30).as_bytes().as_ptr(), pixels, "The pixels must not be copied.");
    }

    #[test]
    fn returns_the_same_pixels_as_the_image_crate_when_an_image_grows() {
        let mut numbers = Numbers(17);
        for (source, target) in [((2_560, 100), (2_560, 101)), ((100, 80), (99, 81)), ((1, 1), (5, 5)), ((60, 40), (240, 160))] {
            assert_same_pixels_as_the_image_crate(&mut numbers, source, target);
        }
    }

    /// The memory a scaler holds, apart from the scaled pixels.
    fn held_bytes<const CHANNELS: usize>(scaler: &RowScaler<u8, CHANNELS>) -> u64 {
        let sums = scaler.open_rows.iter().map(|row| &row.sums).chain(&scaler.spare_sums);
        let windows = scaler.open_rows.iter().map(|row| &row.window).chain(&scaler.next_window).chain(&scaler.columns);
        let numbers = sums.map(Vec::capacity).sum::<usize>() + windows.map(|window| window.weights.capacity()).sum::<usize>();
        (numbers * size_of::<f32>()) as u64
    }

    #[test]
    fn takes_up_no_more_memory_than_announced() {
        let mut numbers = Numbers(13);
        let mut sizes = vec![((2_561, 2_561), (2_560, 2_560)), ((20_000, 9), (2_560, 1)), ((9, 20_000), (1, 2_560)), ((700, 700), (1, 1))];
        for _ in 0..60 {
            let source = (numbers.up_to(900), numbers.up_to(900));
            sizes.push((source, (numbers.up_to(source.0), numbers.up_to(source.1))));
        }

        sizes.extend([((300, 200), (300, 201)), ((300, 200), (900, 600)), ((3, 2), (50, 40))]);

        for (source, target) in sizes {
            let announced = working_bytes(3, source, target);
            let row = vec![0; source.0 as usize * 3];
            let mut scaler = RowScaler::<u8, 3>::new(source, target);
            for _ in 0..source.1 {
                scaler.push_row(&row);
                assert!(held_bytes(&scaler) <= announced, "{source:?} to {target:?}: {} instead of {announced} bytes", held_bytes(&scaler));
            }

            assert_eq!(scaler.into_samples().len(), target.0 as usize * target.1 as usize * 3);
        }
    }

    #[test]
    fn announces_little_memory_for_a_large_image_and_much_for_an_extremely_wide_one() {
        assert!(working_bytes(3, (12_000, 12_000), (2_560, 2_560)) < 2_000_000);
        assert!(working_bytes(3, (100_000_000, 1), (2_560, 1)) > 1_000_000_000);
        assert!(working_bytes(4, (u32::MAX, u32::MAX), (2_560, 2_560)) > 500_000_000_000, "Large numbers must not wrap around.");
    }
}