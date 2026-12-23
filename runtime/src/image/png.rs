//! Reads large PNG images from the file row by row, and scales them down on the way.
//!
//! The `image` crate decodes all pixels of an image before anything else can happen: 432 MB for a
//! screenshot or a map of 12,000 × 12,000 pixels. The `png` crate, which that decoder is built upon,
//! also hands out one row after another. Therefore, this module uses `png` directly, with the settings of
//! the `image` crate, so that both of them return the same pixels.

use std::io::{Read, Seek};

use image::ExtendedColorType;
use image::metadata::Orientation;
use image_scaling::{ByteOrder, row_bytes};
use png::{BitDepth, ColorType, Decoder, DecodingError, Transformations};

use super::file_source::FileSource;
use super::{DecodedImage, ImageErrorCode, ImageFailure, dimensions_with_longest_edge, new_scaler};

/// How many rows are in memory at most, apart from those the scaler holds.
///
/// The decoder collects about four rows before it makes room for new ones, and it needs the previous
/// row to restore the next one. The row we take from it comes on top.
const BUFFERED_ROWS: u64 = 8;

/// Decodes the PNG image in the source when it is larger than the given longest edge, and scales it
/// down to that.
///
/// Returns `None` for an image which has to take the usual route through the `image` crate: a smaller
/// one, and one whose rows are not stored from top to bottom. The caller has to check the source for a
/// failure afterward.
pub(super) fn decode_large_image<R: Read + Seek>(source: &mut FileSource<R>, longest_edge: u32) -> Result<Option<DecodedImage>, ImageFailure> {
    let mut decoder = Decoder::new(source);

    //
    // As in the image crate, colors from a palette become RGB, and samples with fewer than eight bits
    // are widened to eight. Nothing here needs the texts and the color profile, which may be large:
    //
    decoder.set_transformations(Transformations::EXPAND);
    decoder.set_ignore_text_chunk(true);
    decoder.set_ignore_iccp_chunk(true);

    let header = decoder.read_header_info().map_err(decoding_failure)?;
    let (width, height) = header.size();

    //
    // An interlaced image starts with a coarse version of itself, whose pixels are spread over all
    // rows. So none of its rows is complete before almost all of the file was read:
    //
    if width.max(height) <= longest_edge || header.interlaced {
        return Ok(None);
    }

    let mut reader = decoder.read_info().map_err(decoding_failure)?;
    let (color, depth) = reader.output_color_type();
    let Some(color) = row_color(color, depth) else {
        return Ok(None);
    };

    let orientation = reader.info().exif_metadata.as_deref().and_then(Orientation::from_exif_chunk).unwrap_or(Orientation::NoTransforms);
    let target = dimensions_with_longest_edge(width, height, longest_edge);
    let row_bytes = row_bytes(color, width);
    let mut scaler = new_scaler(color, ByteOrder::BigEndian, (width, height), target, row_bytes, row_bytes.saturating_mul(BUFFERED_ROWS))?;

    //
    // After the last row, the decoder also checks what is left of the pixel data:
    //
    let mut row = vec![0; row_bytes as usize];
    while reader.read_row(&mut row).map_err(decoding_failure)?.is_some() {
        scaler.push_row(&row);
    }

    Ok(Some(DecodedImage::new(scaler.into_image(), width, height, orientation)))
}

/// How the pixels lie in the rows the decoder hands out.
fn row_color(color: ColorType, depth: BitDepth) -> Option<ExtendedColorType> {
    match (color, depth) {
        (ColorType::Grayscale, BitDepth::Eight) => Some(ExtendedColorType::L8),
        (ColorType::GrayscaleAlpha, BitDepth::Eight) => Some(ExtendedColorType::La8),
        (ColorType::Rgb, BitDepth::Eight) => Some(ExtendedColorType::Rgb8),
        (ColorType::Rgba, BitDepth::Eight) => Some(ExtendedColorType::Rgba8),
        (ColorType::Grayscale, BitDepth::Sixteen) => Some(ExtendedColorType::L16),
        (ColorType::GrayscaleAlpha, BitDepth::Sixteen) => Some(ExtendedColorType::La16),
        (ColorType::Rgb, BitDepth::Sixteen) => Some(ExtendedColorType::Rgb16),
        (ColorType::Rgba, BitDepth::Sixteen) => Some(ExtendedColorType::Rgba16),
        _ => None,
    }
}

fn decoding_failure(error: DecodingError) -> ImageFailure {
    match error {
        DecodingError::LimitsExceeded => ImageFailure::new(ImageErrorCode::TooManyPixels, format!("The image is too large to decode: {error}")),
        _ => ImageFailure::new(ImageErrorCode::NotDecodable, format!("The image could not be decoded: {error}")),
    }
}

#[cfg(test)]
pub(super) mod tests {
    use super::*;
    use crate::image::MAX_STREAMED_BYTES;
    use crate::image::file_source::tests::CountingFile;
    use image::{DynamicImage, ImageFormat};
    use png::{Encoder, chunk};

    const WIDTH: u32 = 301;
    const HEIGHT: u32 = 83;
    const LONGEST_EDGE: u32 = 90;

    /// Bytes which look random but are the same on every run.
    fn noise(length: usize) -> Vec<u8> {
        let mut state: u32 = 0x1234_5678;
        (0..length)
            .map(|_| {
                state = state.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
                (state >> 24) as u8
            })
            .collect()
    }

    /// The PNG file of an image with the given kind of pixels, whose rows hold these bytes.
    ///
    /// `transparency` goes into the chunk which says what is transparent. An image with a palette gets
    /// one which has a color for every number a pixel can have.
    fn png_file(color: ColorType, depth: BitDepth, width: u32, height: u32, rows: &[u8], transparency: Option<&[u8]>) -> Vec<u8> {
        let mut file = Vec::new();
        let mut encoder = Encoder::new(&mut file, width, height);
        encoder.set_color(color);
        encoder.set_depth(depth);
        if color == ColorType::Indexed {
            encoder.set_palette(noise(3 << depth as usize));
        }

        if let Some(transparency) = transparency {
            encoder.set_trns(transparency.to_vec());
        }

        let mut writer = encoder.write_header().unwrap();
        writer.write_image_data(rows).unwrap();
        writer.finish().unwrap();
        file
    }

    /// The PNG file of a black image, which is small no matter how large the image is.
    pub(in crate::image) fn black_png(width: u32, height: u32) -> Vec<u8> {
        let row_bytes = width.div_ceil(8) as usize;
        png_file(ColorType::Grayscale, BitDepth::One, width, height, &vec![0; row_bytes * height as usize], None)
    }

    fn decode(png: Vec<u8>, longest_edge: u32) -> Result<Option<DecodedImage>, ImageFailure> {
        decode_large_image(&mut FileSource::new(CountingFile::new(png)).unwrap(), longest_edge)
    }

    #[test]
    fn every_kind_gives_the_same_pixels_as_the_image_crate() {
        use BitDepth::{Eight, Four, One, Sixteen, Two};
        use ColorType::{Grayscale, GrayscaleAlpha, Indexed, Rgb, Rgba};

        let palette_transparency: &[u8] = &[0, 90, 180, 255];
        for (color, depth, transparency) in [
            (Grayscale, One, None),
            (Grayscale, Two, None),
            (Grayscale, Four, None),
            (Grayscale, Eight, None),
            (Grayscale, Sixteen, None),
            (Grayscale, Two, Some(&[0, 1][..])),
            (Grayscale, Sixteen, Some(&[1, 2][..])),
            (GrayscaleAlpha, Eight, None),
            (GrayscaleAlpha, Sixteen, None),
            (Rgb, Eight, None),
            (Rgb, Sixteen, None),
            (Rgb, Eight, Some(&[0, 1, 0, 2, 0, 3][..])),
            (Rgba, Eight, None),
            (Rgba, Sixteen, None),
            (Indexed, One, None),
            (Indexed, Two, Some(palette_transparency)),
            (Indexed, Four, Some(palette_transparency)),
            (Indexed, Eight, None),
        ] {
            let kind = format!("{color:?}, {depth:?}, transparency {transparency:?}");
            let row_bytes = (WIDTH as usize * color.samples() * depth as usize).div_ceil(8);
            let file = png_file(color, depth, WIDTH, HEIGHT, &noise(row_bytes * HEIGHT as usize), transparency);

            let whole = image::load_from_memory_with_format(&file, ImageFormat::Png).unwrap();
            let (width, height) = dimensions_with_longest_edge(WIDTH, HEIGHT, LONGEST_EDGE);
            let expected = image_scaling::scale(whole, width, height);

            let decoded = decode(file, LONGEST_EDGE).unwrap().unwrap();
            assert_eq!(decoded.image.color(), expected.color(), "{kind}");
            assert!(decoded.image == expected, "{kind}");
            assert_eq!((decoded.source_width, decoded.source_height), (WIDTH, HEIGHT), "{kind}");
        }
    }

    #[test]
    fn a_small_and_an_interlaced_image_take_the_usual_route() {
        let file = black_png(WIDTH, HEIGHT);
        assert!(decode(file.clone(), WIDTH).unwrap().is_none());
        assert!(decode(file, WIDTH - 1).unwrap().is_some());

        let interlaced = interlaced_png(&noise(WIDTH as usize));
        assert!(decode(interlaced, LONGEST_EDGE).unwrap().is_none());
    }

    /// The PNG file of an interlaced image with a single row of gray pixels.
    ///
    /// The encoder of the `png` crate stores all rows from top to bottom, so this puts the file together
    /// itself. Of the seven passes, those which start below the first row are empty here.
    pub(in crate::image) fn interlaced_png(pixels: &[u8]) -> Vec<u8> {
        let mut passes = Vec::new();
        for (first, step) in [(0, 8), (4, 8), (2, 4), (1, 2)] {
            passes.push(0); // no filter
            passes.extend(pixels.iter().skip(first).step_by(step));
        }

        //
        // The pixel data of a PNG file are a zlib stream. Here, it has a single block, which is not
        // compressed:
        //
        let length = u16::try_from(passes.len()).unwrap();
        let mut stream = vec![0x78, 0x01, 0x01];
        stream.extend_from_slice(&length.to_le_bytes());
        stream.extend_from_slice(&(!length).to_le_bytes());
        stream.extend_from_slice(&passes);

        let (low, high) = passes.iter().fold((1, 0), |(low, high), byte| {
            let low = (low + u32::from(*byte)) % 65_521;
            (low, (high + low) % 65_521)
        });

        stream.extend_from_slice(&(high << 16 | low).to_be_bytes());

        let mut header = (pixels.len() as u32).to_be_bytes().to_vec();
        header.extend_from_slice(&[0, 0, 0, 1]); // one row
        header.extend_from_slice(&[8, 0, 0, 0, 1]); // eight bits, gray, and interlaced

        [b"\x89PNG\r\n\x1A\n".to_vec(), encoded_chunk(chunk::IHDR, &header), encoded_chunk(chunk::IDAT, &stream), encoded_chunk(chunk::IEND, &[])].concat()
    }

    /// A chunk of a PNG file, with its length and its checksum.
    fn encoded_chunk(kind: chunk::ChunkType, content: &[u8]) -> Vec<u8> {
        const START_OF_FILE: usize = 8 + 25;

        //
        // The encoder only writes a chunk into a whole file, behind the signature and the header:
        //
        let mut file = Vec::new();
        let mut writer = Encoder::new(&mut file, 1, 1).write_header().unwrap();
        writer.write_chunk(kind, content).unwrap();
        drop(writer);
        file[START_OF_FILE..START_OF_FILE + 12 + content.len()].to_vec()
    }

    #[test]
    fn a_large_file_is_read_once_and_piece_by_piece() {
        let row_bytes = 3_000 * 3;
        let file = png_file(ColorType::Rgb, BitDepth::Eight, 3_000, 300, &noise(row_bytes * 300), None);
        let file_bytes = file.len() as u64;
        assert!(file_bytes > 2_500_000, "Noise does not compress.");

        let file = CountingFile::new(file);
        let counter = file.counter();
        assert!(decode_large_image(&mut FileSource::new(file).unwrap(), LONGEST_EDGE).unwrap().is_some());
        assert!(counter.bytes.get() <= file_bytes, "{} of {file_bytes} bytes", counter.bytes.get());
        assert!(counter.largest_read.get() <= 64 * 1024, "{}", counter.largest_read.get());
    }

    #[test]
    fn an_image_which_breaks_off_is_not_decodable() {
        let mut file = png_file(ColorType::Rgb, BitDepth::Eight, WIDTH, HEIGHT, &noise((WIDTH * HEIGHT * 3) as usize), None);
        file.truncate(file.len() / 2);
        assert_eq!(decode(file, LONGEST_EDGE).err().unwrap().code, ImageErrorCode::NotDecodable);
    }

    /// Changes the size in the header of a PNG file, which has to come with a checksum.
    pub(in crate::image) fn with_claimed_size(mut png: Vec<u8>, width: u32, height: u32) -> Vec<u8> {
        png[16..20].copy_from_slice(&width.to_be_bytes());
        png[20..24].copy_from_slice(&height.to_be_bytes());

        let header = encoded_chunk(chunk::IHDR, &png[16..29]);
        png[8..33].copy_from_slice(&header);
        png
    }

    #[test]
    fn an_image_which_takes_too_long_or_too_much_memory_is_refused() {
        //
        // Both images only claim their size. The one which fits fails later, at its missing rows:
        //
        let largest_height = (MAX_STREAMED_BYTES / 30_000) as u32;
        let file = black_png(WIDTH, HEIGHT);
        assert_eq!(decode(with_claimed_size(file.clone(), 30_000, largest_height), LONGEST_EDGE).err().unwrap().code, ImageErrorCode::NotDecodable);
        assert_eq!(decode(with_claimed_size(file.clone(), 30_000, largest_height + 1), LONGEST_EDGE).err().unwrap().code, ImageErrorCode::TooManyPixels);
        assert_eq!(decode(with_claimed_size(file, i32::MAX as u32, 1), LONGEST_EDGE).err().unwrap().code, ImageErrorCode::TooManyPixels);
    }

    #[test]
    fn a_picture_with_more_pixels_than_fit_into_memory_is_scaled_down() {
        //
        // 30,000 x 20,000 pixels are more than the 512 MiB which the image crate may take up:
        //
        let decoded = decode(black_png(30_000, 20_000), 300).unwrap().unwrap();
        assert_eq!(decoded.image, DynamicImage::new_luma8(300, 200));
        assert_eq!((decoded.source_width, decoded.source_height), (30_000, 20_000));
    }
}