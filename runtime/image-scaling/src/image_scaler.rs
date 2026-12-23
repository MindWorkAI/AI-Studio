//! Scales an image while a decoder still reads it.

use image::{DynamicImage, ExtendedColorType, ImageBuffer, Luma, LumaA, Pixel, Primitive, Rgb, Rgba};

use crate::{RowScaler, Sample};

/// In which order the two bytes of a sample with 16 bits follow each other.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ByteOrder {
    /// The order this computer uses.
    Native,

    /// The high byte comes first, as in a PNG file.
    BigEndian,
}

/// Scales an image whose rows arrive one after another, as the bytes a decoder hands out.
///
/// This way, the image never has to be in memory as a whole. The result has the same pixels as when
/// the image was decoded first and then went through [`crate::scale`].
pub struct ImageScaler {
    rows: Box<dyn ByteRows>,
}

impl ImageScaler {
    /// Prepares scaling an image to exactly the given dimensions.
    ///
    /// `color` says how the pixels lie in the rows. Black and white images with one bit per pixel
    /// become grayscale, and CMYK becomes RGB, with the formulas of the `image` crate. Returns `None`
    /// for all other kinds of pixels which [`DynamicImage`] cannot hold as they are, and for
    /// floating-point numbers.
    ///
    /// # Panics
    ///
    /// When the source has no pixels.
    pub fn new(color: ExtendedColorType, byte_order: ByteOrder, source: (u32, u32), target: (u32, u32)) -> Option<Self> {
        let read_u16 = match byte_order {
            ByteOrder::Native => copy_native_u16,
            ByteOrder::BigEndian => copy_big_endian_u16,
        };

        let rows: Box<dyn ByteRows> = match color {
            ExtendedColorType::L1 => Box::new(TypedRows::<Luma<u8>, u8, 1>::new(color, expand_bits, source, target)),
            ExtendedColorType::L8 => Box::new(TypedRows::<Luma<u8>, u8, 1>::new(color, copy_u8, source, target)),
            ExtendedColorType::La8 => Box::new(TypedRows::<LumaA<u8>, u8, 2>::new(color, copy_u8, source, target)),
            ExtendedColorType::Rgb8 => Box::new(TypedRows::<Rgb<u8>, u8, 3>::new(color, copy_u8, source, target)),
            ExtendedColorType::Rgba8 => Box::new(TypedRows::<Rgba<u8>, u8, 4>::new(color, copy_u8, source, target)),
            ExtendedColorType::Cmyk8 => Box::new(TypedRows::<Rgb<u8>, u8, 3>::new(color, convert_cmyk8, source, target)),
            ExtendedColorType::L16 => Box::new(TypedRows::<Luma<u16>, u16, 1>::new(color, read_u16, source, target)),
            ExtendedColorType::La16 => Box::new(TypedRows::<LumaA<u16>, u16, 2>::new(color, read_u16, source, target)),
            ExtendedColorType::Rgb16 => Box::new(TypedRows::<Rgb<u16>, u16, 3>::new(color, read_u16, source, target)),
            ExtendedColorType::Rgba16 => Box::new(TypedRows::<Rgba<u16>, u16, 4>::new(color, read_u16, source, target)),
            ExtendedColorType::Cmyk16 if byte_order == ByteOrder::Native => Box::new(TypedRows::<Rgb<u16>, u16, 3>::new(color, convert_cmyk16, source, target)),
            _ => return None,
        };

        Some(Self { rows })
    }

    /// Takes the next row of the source.
    ///
    /// # Panics
    ///
    /// When the row does not have [`row_bytes`] bytes, or when the source has no further row.
    pub fn push_row(&mut self, row: &[u8]) {
        self.rows.push_row(row);
    }

    /// The scaled image.
    ///
    /// # Panics
    ///
    /// When some rows of the source are still missing.
    pub fn into_image(self) -> DynamicImage {
        self.rows.into_image()
    }
}

/// How many bytes a row with the given number of pixels has. Every row starts with a whole byte.
pub fn row_bytes(color: ExtendedColorType, width: u32) -> u64 {
    (u64::from(width) * u64::from(color.bits_per_pixel())).div_ceil(8)
}

/// Hides which kind of pixels the image has.
trait ByteRows {
    fn push_row(&mut self, row: &[u8]);
    fn into_image(self: Box<Self>) -> DynamicImage;
}

/// Reads the samples of a row from its bytes. The samples have the right length already.
type ReadSamples<S> = fn(&[u8], &mut [S]);

/// The rows of an image with the given kind of pixels, whose number of samples is `CHANNELS`.
struct TypedRows<P: Pixel, S, const CHANNELS: usize> {
    scaler: RowScaler<S, CHANNELS>,
    read_samples: ReadSamples<S>,

    /// How many bytes a row has to have.
    row_bytes: u64,

    /// The samples of the row which is taken right now.
    row: Vec<S>,

    target: (u32, u32),
    into_image: fn(ImageBuffer<P, Vec<P::Subpixel>>) -> DynamicImage,
}

impl<P, S, const CHANNELS: usize> TypedRows<P, S, CHANNELS>
where
    P: Pixel<Subpixel = S>,
    S: Sample + Primitive,
    DynamicImage: From<ImageBuffer<P, Vec<S>>>,
{
    fn new(color: ExtendedColorType, read_samples: ReadSamples<S>, source: (u32, u32), target: (u32, u32)) -> Self {
        Self {
            scaler: RowScaler::new(source, target),
            read_samples,
            row_bytes: row_bytes(color, source.0),
            row: vec![S::DEFAULT_MIN_VALUE; source.0 as usize * CHANNELS],
            target,
            into_image: DynamicImage::from,
        }
    }
}

impl<P, S, const CHANNELS: usize> ByteRows for TypedRows<P, S, CHANNELS>
where
    P: Pixel<Subpixel = S>,
    S: Sample + Primitive,
{
    fn push_row(&mut self, row: &[u8]) {
        assert_eq!(row.len() as u64, self.row_bytes, "The row does not fit the width of the source.");
        (self.read_samples)(row, &mut self.row);
        self.scaler.push_row(&self.row);
    }

    fn into_image(self: Box<Self>) -> DynamicImage {
        let (width, height) = self.target;
        let scaled = ImageBuffer::from_raw(width, height, self.scaler.into_samples()).expect("Every row of the source has to be taken first.");
        (self.into_image)(scaled)
    }
}

fn copy_u8(bytes: &[u8], samples: &mut [u8]) {
    samples.copy_from_slice(bytes);
}

fn copy_native_u16(bytes: &[u8], samples: &mut [u16]) {
    let (pairs, _) = bytes.as_chunks();
    for (sample, pair) in samples.iter_mut().zip(pairs) {
        *sample = u16::from_ne_bytes(*pair);
    }
}

fn copy_big_endian_u16(bytes: &[u8], samples: &mut [u16]) {
    let (pairs, _) = bytes.as_chunks();
    for (sample, pair) in samples.iter_mut().zip(pairs) {
        *sample = u16::from_be_bytes(*pair);
    }
}

/// Turns each bit, starting with the highest one of a byte, into black or white.
fn expand_bits(bytes: &[u8], samples: &mut [u8]) {
    for (pixels, byte) in samples.chunks_mut(8).zip(bytes) {
        for (position, pixel) in pixels.iter_mut().enumerate() {
            *pixel = if byte & (0b1000_0000 >> position) == 0 { u8::MIN } else { u8::MAX };
        }
    }
}

fn convert_cmyk8(bytes: &[u8], samples: &mut [u8]) {
    let (inks, _) = bytes.as_chunks::<4>();
    let (pixels, _) = samples.as_chunks_mut::<3>();
    for (pixel, [cyan, magenta, yellow, key]) in pixels.iter_mut().zip(inks) {
        let lightness = 1.0 - f32::from(*key) / 255.0;
        *pixel = [cyan, magenta, yellow].map(|ink| ((255.0 - f32::from(*ink)) * lightness) as u8);
    }
}

fn convert_cmyk16(bytes: &[u8], samples: &mut [u16]) {
    let (inks, _) = bytes.as_chunks::<8>();
    let (pixels, _) = samples.as_chunks_mut::<3>();
    for (pixel, inks) in pixels.iter_mut().zip(inks) {
        let mut values = [0; 4];
        copy_native_u16(inks, &mut values);

        let [cyan, magenta, yellow, key] = values;
        let lightness = 1.0 - f32::from(key) / 65_535.0;
        *pixel = [cyan, magenta, yellow].map(|ink| ((65_535.0 - f32::from(ink)) * lightness) as u16);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::scale;
    use crate::tests::{Numbers, noise_of_every_kind};

    const SOURCE: (u32, u32) = (203, 90);
    const TARGET: (u32, u32) = (64, 28);

    /// Scales an image from the bytes of its rows.
    fn scale_rows(color: ExtendedColorType, byte_order: ByteOrder, bytes: &[u8]) -> DynamicImage {
        let mut scaler = ImageScaler::new(color, byte_order, SOURCE, TARGET).unwrap();
        for row in bytes.chunks_exact(row_bytes(color, SOURCE.0) as usize) {
            scaler.push_row(row);
        }

        scaler.into_image()
    }

    #[test]
    fn rows_of_bytes_give_the_same_pixels_as_the_whole_image() {
        let mut kinds = 0;
        for image in noise_of_every_kind(&mut Numbers(19), SOURCE.0, SOURCE.1) {
            let color = ExtendedColorType::from(image.color());
            if matches!(color, ExtendedColorType::Rgb32F | ExtendedColorType::Rgba32F) {
                assert!(ImageScaler::new(color, ByteOrder::Native, SOURCE, TARGET).is_none());
                continue;
            }

            let native = image.as_bytes().to_vec();
            let big_endian = match image.color().bytes_per_pixel() / image.color().channel_count() {
                2 => native.as_chunks::<2>().0.iter().flat_map(|pair| u16::from_ne_bytes(*pair).to_be_bytes()).collect(),
                _ => native.clone(),
            };

            let expected = scale(image, TARGET.0, TARGET.1);
            assert!(scale_rows(color, ByteOrder::Native, &native) == expected, "{color:?}");
            assert!(scale_rows(color, ByteOrder::BigEndian, &big_endian) == expected, "{color:?}, high byte first");
            kinds += 1;
        }

        assert_eq!(kinds, 8);
    }

    #[test]
    fn bits_become_black_and_white() {
        let mut samples = [7; 11];
        expand_bits(&[0b1010_0001, 0b0101_1111], &mut samples);
        assert_eq!(samples, [255, 0, 255, 0, 0, 0, 0, 255, 0, 255, 0], "What follows the last pixel of a row does not count.");
        assert_eq!(row_bytes(ExtendedColorType::L1, 11), 2);
    }

    #[test]
    fn inks_become_red_green_and_blue() {
        let mut pixels = [7; 9];
        convert_cmyk8(&[0, 0, 0, 0, 255, 0, 51, 0, 10, 20, 30, 255], &mut pixels);
        assert_eq!(pixels, [255, 255, 255, 0, 255, 204, 0, 0, 0]);

        let mut pixels = [7; 6];
        let inks: Vec<u8> = [0_u16, 0, 0, 0, 65_535, 0, 13_107, 0].into_iter().flat_map(u16::to_ne_bytes).collect();
        convert_cmyk16(&inks, &mut pixels);
        assert_eq!(pixels, [65_535, 65_535, 65_535, 0, 65_535, 52_428]);
    }

    #[test]
    #[should_panic(expected = "The row does not fit the width of the source.")]
    fn a_row_of_another_width_is_refused() {
        ImageScaler::new(ExtendedColorType::Rgb8, ByteOrder::Native, SOURCE, TARGET).unwrap().push_row(&[0; 3]);
    }
}