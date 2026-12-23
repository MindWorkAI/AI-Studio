//! Reads large TIFF images from the file piece by piece, and scales them down on the way.
//!
//! The `image` crate decodes all pixels of an image before anything else can happen, and then copies
//! them once more: 864 MB for a scan of 12,000 × 12,000 pixels. The `tiff` crate, which that decoder is
//! built upon, also hands out one strip or one tile after another. Therefore, this module uses `tiff`
//! directly, and treats the pixels as the `image` crate does, so that both of them return the same ones.

use std::io::{Read, Seek};

use image::ExtendedColorType;
use image::metadata::Orientation;
use image_scaling::{ByteOrder, row_bytes};
use tiff::decoder::{ChunkType, Decoder, Limits};
use tiff::tags::{CompressionMethod, PlanarConfiguration, SampleFormat, Tag};
use tiff::{ColorType, TiffError};

use super::file_source::FileSource;
use super::{DecodedImage, ImageErrorCode, ImageFailure, dimensions_with_longest_edge, new_scaler};

/// How much memory the compressed data of a JPEG chunk take up, as a multiple of their size.
///
/// The decoder does not say how long they are when it loads them. So their buffer doubles its size
/// again and again, and while it grows, the old one exists as well.
const JPEG_DATA_COPIES: u64 = 3;

/// Decodes the TIFF image in the source when it is larger than the given longest edge, and scales it
/// down to that.
///
/// Returns `None` for an image which has to take the usual route through the `image` crate: a smaller
/// one, and one whose pixels are stored in a way that this function does not know. The caller has to
/// check the source for a failure afterward.
pub(super) fn decode_large_image<R: Read + Seek>(source: &mut FileSource<R>, longest_edge: u32) -> Result<Option<DecodedImage>, ImageFailure> {
    let mut decoder = Decoder::new(source).map_err(decoding_failure)?;
    let (width, height) = decoder.dimensions().map_err(decoding_failure)?;
    if width.max(height) <= longest_edge {
        return Ok(None);
    }

    let Some(color) = row_color(&mut decoder).map_err(decoding_failure)? else {
        return Ok(None);
    };

    //
    // The pixels lie in chunks: either strips, which are as wide as the image, or tiles. The chunks next
    // to each other form a band. The bits of a pixel have to start with a whole byte in every chunk:
    //
    let (chunk_width, chunk_height) = decoder.chunk_dimensions();
    let chunks_per_band = width.div_ceil(chunk_width);
    if chunks_per_band > 1 && !(u64::from(chunk_width) * u64::from(color.bits_per_pixel())).is_multiple_of(8) {
        return Ok(None);
    }

    //
    // A tile at the right edge of the image has the same width as all others in the file, and the
    // decoder skips what lies beyond the edge. It also skips samples which are no colors:
    //
    let stored_samples = decoder.find_tag_unsigned::<u16>(Tag::SamplesPerPixel).map_err(decoding_failure)?.unwrap_or(1);
    let bits_per_sample = color.bits_per_pixel() / u16::from(color.channel_count());
    let stored_chunk_row_bytes = (u64::from(chunk_width) * u64::from(stored_samples) * u64::from(bits_per_sample)).div_ceil(8);

    let row_bytes_of_image = row_bytes(color, width);
    let band_bytes = row_bytes_of_image.saturating_mul(u64::from(chunk_height.min(height)));
    let mut buffered_bytes = band_bytes.saturating_add(row_bytes_of_image).saturating_add(stored_chunk_row_bytes);

    //
    // Only a chunk which is compressed as JPEG is decoded as a whole before the decoder hands it out. A
    // tile always has all of its rows, but a strip ends with the image: to put all rows into one strip,
    // many programs claim more than four billion rows for it:
    //
    let compression = decoder.find_tag_unsigned::<u16>(Tag::Compression).map_err(decoding_failure)?;
    if compression == Some(CompressionMethod::ModernJPEG.to_u16()) {
        let stored_rows = match decoder.get_chunk_type() {
            ChunkType::Strip => chunk_height.min(height),
            ChunkType::Tile => chunk_height,
        };

        let chunk_bytes = stored_chunk_row_bytes.saturating_mul(u64::from(stored_rows));
        let data_bytes = largest_chunk_data(&mut decoder).map_err(decoding_failure)?;
        buffered_bytes = buffered_bytes.saturating_add(chunk_bytes).saturating_add(data_bytes.saturating_mul(JPEG_DATA_COPIES));
    }

    let orientation = decoder
        .find_tag(Tag::Orientation)
        .map_err(decoding_failure)?
        .and_then(|value| Orientation::from_exif(value.into_u16().ok()?.min(255) as u8))
        .unwrap_or(Orientation::NoTransforms);

    let target = dimensions_with_longest_edge(width, height, longest_edge);
    let stored_row_bytes = stored_chunk_row_bytes.saturating_mul(u64::from(chunks_per_band));
    let mut scaler = new_scaler(color, ByteOrder::Native, (width, height), target, stored_row_bytes, buffered_bytes)?;

    //
    // The decoder refuses a chunk with many bytes in the file, although it only loads it into memory
    // when it is compressed as JPEG, which counts above. Many programs store all rows in a single strip:
    //
    let mut limits = Limits::default();
    limits.intermediate_buffer_size = usize::MAX;
    let mut decoder = decoder.with_limits(limits);

    let chunk_row_bytes = row_bytes(color, chunk_width.min(width)) as usize;
    let mut band = vec![0; band_bytes as usize];
    let mut row = vec![0; row_bytes_of_image as usize];
    for (first_row, first_chunk) in (0..height).step_by(chunk_height as usize).zip((0..).step_by(chunks_per_band as usize)) {
        //
        // In the band, one chunk follows the other. The last one may have fewer columns, and in the
        // last band, all of them may have fewer rows:
        //
        let rows = chunk_height.min(height - first_row) as usize;
        let band = &mut band[..row.len() * rows];
        for (index, chunk) in (first_chunk..).zip(band.chunks_mut(chunk_row_bytes * rows)) {
            decoder.read_chunk_bytes(index, chunk).map_err(decoding_failure)?;
        }

        for row_index in 0..rows {
            for (target, chunk) in row.chunks_mut(chunk_row_bytes).zip(band.chunks(chunk_row_bytes * rows)) {
                let start = row_index * target.len();
                target.copy_from_slice(&chunk[start..start + target.len()]);
            }

            scaler.push_row(&row);
        }
    }

    Ok(Some(DecodedImage::new(scaler.into_image(), width, height, orientation)))
}

/// How the pixels lie in the chunks the decoder hands out, or `None` when they are of a kind which
/// takes the usual route.
///
/// These are floating-point numbers, images which store each color on its own, and everything the
/// `image` crate does not know either.
fn row_color<R: Read + Seek>(decoder: &mut Decoder<R>) -> Result<Option<ExtendedColorType>, TiffError> {
    let sample_formats = decoder.find_tag_unsigned_vec::<u16>(Tag::SampleFormat)?.unwrap_or_default();
    if sample_formats.iter().any(|format| *format != SampleFormat::Uint.to_u16()) {
        return Ok(None);
    }

    let planes = decoder.find_tag_unsigned::<u16>(Tag::PlanarConfiguration)?;
    if planes.is_some_and(|planes| planes != PlanarConfiguration::Chunky.to_u16()) {
        return Ok(None);
    }

    Ok(match decoder.colortype()? {
        ColorType::Gray(1) => Some(ExtendedColorType::L1),
        ColorType::Gray(8) => Some(ExtendedColorType::L8),
        ColorType::RGB(8) => Some(ExtendedColorType::Rgb8),
        ColorType::RGBA(8) => Some(ExtendedColorType::Rgba8),
        ColorType::CMYK(8) => Some(ExtendedColorType::Cmyk8),
        ColorType::Gray(16) => Some(ExtendedColorType::L16),
        ColorType::RGB(16) => Some(ExtendedColorType::Rgb16),
        ColorType::RGBA(16) => Some(ExtendedColorType::Rgba16),
        ColorType::CMYK(16) => Some(ExtendedColorType::Cmyk16),
        _ => None,
    })
}

/// How many bytes the largest chunk has in the file.
fn largest_chunk_data<R: Read + Seek>(decoder: &mut Decoder<R>) -> Result<u64, TiffError> {
    let tag = match decoder.get_chunk_type() {
        ChunkType::Strip => Tag::StripByteCounts,
        ChunkType::Tile => Tag::TileByteCounts,
    };

    let byte_counts = decoder.find_tag_unsigned_vec::<u64>(tag)?;
    Ok(byte_counts.into_iter().flatten().max().unwrap_or(0))
}

fn decoding_failure(error: TiffError) -> ImageFailure {
    match error {
        TiffError::LimitsExceeded => ImageFailure::new(ImageErrorCode::TooManyPixels, format!("The image is too large to decode: {error}")),
        _ => ImageFailure::new(ImageErrorCode::NotDecodable, format!("The image could not be decoded: {error}")),
    }
}

#[cfg(test)]
pub(super) mod tests {
    use super::*;
    use crate::image::file_source::tests::CountingFile;
    use crate::image::tests::noise;
    use image::codecs::jpeg::JpegEncoder;
    use image::{DynamicImage, ImageFormat};
    use tiff::encoder::{Compression, DeflateLevel, Predictor, TiffEncoder, colortype};
    use tiff::tags::{ExtraSamples, PhotometricInterpretation};

    const WIDTH: u32 = 301;
    const HEIGHT: u32 = 83;
    const LONGEST_EDGE: u32 = 90;

    /// Chunks which are much smaller than the image, which do not fill it evenly, and which hold all
    /// of it at once.
    const EVERY_LAYOUT: [Layout; 7] = [
        Layout::Strips(1),
        Layout::Strips(10),
        Layout::Strips(HEIGHT),
        Layout::Strips(u32::MAX),
        Layout::Tiles(16, 16),
        Layout::Tiles(64, 32),
        Layout::Tiles(320, 96),
    ];

    /// How the rows are spread over the chunks of a file.
    #[derive(Debug, Clone, Copy)]
    pub(in crate::image) enum Layout {
        /// Strips with this many rows. The last one, which may be the only one, may have fewer.
        Strips(u32),

        /// Tiles with this width and height. All of them have the same size.
        Tiles(u32, u32),
    }

    /// What the tests write into a TIFF file.
    #[derive(Debug, Clone)]
    pub(in crate::image) struct TiffImage {
        pub width: u32,
        pub height: u32,
        pub layout: Layout,
        pub color: PhotometricInterpretation,
        pub bits: u32,
        pub samples: u32,
        pub is_big_endian: bool,

        /// Tags beyond those which every image needs.
        pub further_tags: Vec<(Tag, Vec<u32>)>,
    }

    impl TiffImage {
        /// An image whose pixels have one sample with eight bits.
        pub(in crate::image) fn gray(width: u32, height: u32, layout: Layout) -> Self {
            Self {
                width,
                height,
                layout,
                color: PhotometricInterpretation::BlackIsZero,
                bits: 8,
                samples: 1,
                is_big_endian: false,
                further_tags: Vec::new(),
            }
        }

        fn chunk_count(&self) -> usize {
            match self.layout {
                Layout::Strips(rows) => self.height.div_ceil(rows) as usize,
                Layout::Tiles(width, height) => (self.width.div_ceil(width) * self.height.div_ceil(height)) as usize,
            }
        }

        /// How many bytes each chunk has when it is not compressed.
        fn chunk_bytes(&self) -> Vec<usize> {
            let bytes = |width: u32, height: u32| (width * self.samples * self.bits).div_ceil(8) as usize * height as usize;
            match self.layout {
                Layout::Strips(rows) => (0..self.height).step_by(rows as usize).map(|first| bytes(self.width, rows.min(self.height - first))).collect(),
                Layout::Tiles(width, height) => vec![bytes(width, height); self.chunk_count()],
            }
        }

        /// The file of this image with random pixels.
        fn file_with_noise(&self) -> Vec<u8> {
            let chunk_bytes = self.chunk_bytes();
            let pixels = noise(chunk_bytes.iter().sum());
            let mut rest = pixels.as_slice();
            let chunks: Vec<_> = chunk_bytes.into_iter().map(|bytes| rest.split_off(..bytes).unwrap()).collect();
            self.file(&chunks)
        }

        /// The file of this image with the given chunks.
        pub(in crate::image) fn file(&self, chunks: &[&[u8]]) -> Vec<u8> {
            const HEADER_BYTES: usize = 8;
            const ENTRY_BYTES: usize = 12;

            let (offsets, byte_counts, mut tags) = match self.layout {
                Layout::Strips(rows) => (Tag::StripOffsets, Tag::StripByteCounts, vec![(Tag::RowsPerStrip, vec![rows])]),
                Layout::Tiles(width, height) => (Tag::TileOffsets, Tag::TileByteCounts, vec![(Tag::TileWidth, vec![width]), (Tag::TileLength, vec![height])]),
            };

            tags.push((Tag::ImageWidth, vec![self.width]));
            tags.push((Tag::ImageLength, vec![self.height]));
            tags.push((Tag::BitsPerSample, vec![self.bits; self.samples as usize]));
            tags.push((Tag::SamplesPerPixel, vec![self.samples]));
            tags.push((Tag::PhotometricInterpretation, vec![u32::from(self.color.to_u16())]));
            tags.push((byte_counts, chunks.iter().map(|chunk| chunk.len() as u32).collect()));
            tags.extend(self.further_tags.iter().cloned());

            //
            // The chunks follow the directory, and what does not fit into the directory follows them:
            //
            let first_chunk = HEADER_BYTES + 2 + (tags.len() + 1) * ENTRY_BYTES + 4;
            let chunk_starts = chunks.iter().scan(first_chunk, |next, chunk| {
                let start = *next;
                *next += chunk.len();
                Some(start as u32)
            });

            tags.push((offsets, chunk_starts.collect()));
            tags.sort_by_key(|(tag, _)| tag.to_u16());

            let u16_bytes = |value: u16| if self.is_big_endian { value.to_be_bytes() } else { value.to_le_bytes() };
            let u32_bytes = |value: u32| if self.is_big_endian { value.to_be_bytes() } else { value.to_le_bytes() };

            let mut file = if self.is_big_endian { b"MM".to_vec() } else { b"II".to_vec() };
            file.extend(u16_bytes(42));
            file.extend(u32_bytes(HEADER_BYTES as u32));
            file.extend(u16_bytes(tags.len() as u16));

            let pixels = chunks.concat();
            let mut appendix: Vec<u8> = Vec::new();
            for (tag, values) in tags {
                let fits_into_u16 = values.iter().all(|value| u16::try_from(*value).is_ok());
                let mut bytes: Vec<u8> = values
                    .iter()
                    .flat_map(|value| if fits_into_u16 { u16_bytes(*value as u16).to_vec() } else { u32_bytes(*value).to_vec() })
                    .collect();

                if bytes.len() > 4 {
                    let start = first_chunk + pixels.len() + appendix.len();
                    appendix.append(&mut bytes);
                    bytes = u32_bytes(start as u32).to_vec();
                }

                bytes.resize(4, 0);
                file.extend(u16_bytes(tag.to_u16()));
                file.extend(u16_bytes(if fits_into_u16 { 3 } else { 4 }));
                file.extend(u32_bytes(values.len() as u32));
                file.extend(bytes);
            }

            file.extend([0; 4]); // no further directory
            file.extend(pixels);
            file.extend(appendix);
            file
        }
    }

    fn decode(tiff: Vec<u8>, longest_edge: u32) -> Result<Option<DecodedImage>, ImageFailure> {
        decode_large_image(&mut FileSource::new(CountingFile::new(tiff)).unwrap(), longest_edge)
    }

    /// Checks that this module returns the same pixels as the `image` crate.
    fn assert_same_pixels(file: Vec<u8>, kind: &str) {
        let whole = image::load_from_memory_with_format(&file, ImageFormat::Tiff).unwrap_or_else(|error| panic!("{kind}: {error}"));
        assert_pixels(file, whole, kind);
    }

    /// Checks that this module returns the given image, scaled down.
    fn assert_pixels(file: Vec<u8>, whole: DynamicImage, kind: &str) {
        let source = (whole.width(), whole.height());
        let (width, height) = dimensions_with_longest_edge(source.0, source.1, LONGEST_EDGE);
        let expected = image_scaling::scale(whole, width, height);

        let decoded = decode(file, LONGEST_EDGE).unwrap().unwrap_or_else(|| panic!("{kind}: The image took the usual route."));
        assert_eq!(decoded.image.color(), expected.color(), "{kind}");
        assert!(decoded.image == expected, "{kind}");
        assert_eq!((decoded.source_width, decoded.source_height), source, "{kind}");
    }

    #[test]
    fn every_kind_gives_the_same_pixels_as_the_image_crate() {
        use PhotometricInterpretation::{BlackIsZero, CMYK, RGB, WhiteIsZero};

        for (color, bits, samples) in [
            (BlackIsZero, 1, 1),
            (WhiteIsZero, 1, 1),
            (BlackIsZero, 8, 1),
            (WhiteIsZero, 8, 1),
            (BlackIsZero, 16, 1),
            (WhiteIsZero, 16, 1),
            (RGB, 8, 3),
            (RGB, 16, 3),
            (CMYK, 8, 4),
            (CMYK, 16, 4),
        ] {
            for layout in EVERY_LAYOUT {
                for is_big_endian in [false, true] {
                    let image = TiffImage {
                        color,
                        bits,
                        samples,
                        is_big_endian,
                        ..TiffImage::gray(WIDTH, HEIGHT, layout)
                    };

                    assert_same_pixels(image.file_with_noise(), &format!("{image:?}"));
                }
            }
        }
    }

    #[test]
    fn a_fourth_sample_is_either_transparency_or_left_out() {
        for bits in [8, 16] {
            for layout in EVERY_LAYOUT {
                for is_big_endian in [false, true] {
                    let image = |fourth_sample: ExtraSamples| TiffImage {
                        color: PhotometricInterpretation::RGB,
                        bits,
                        samples: 4,
                        is_big_endian,
                        further_tags: vec![(Tag::ExtraSamples, vec![u32::from(fourth_sample.to_u16())])],
                        ..TiffImage::gray(WIDTH, HEIGHT, layout)
                    };

                    let transparent = image(ExtraSamples::UnassociatedAlpha);
                    let file = transparent.file_with_noise();
                    assert_same_pixels(file.clone(), &format!("{transparent:?}"));

                    //
                    // Without a meaning, the fourth sample goes. For such an image in tiles, the image
                    // crate mixes up the pixels, so the transparent one with the same bytes says what
                    // is right:
                    //
                    let whole = image::load_from_memory_with_format(&file, ImageFormat::Tiff).unwrap();
                    let expected = if bits == 8 { DynamicImage::ImageRgb8(whole.to_rgb8()) } else { DynamicImage::ImageRgb16(whole.to_rgb16()) };
                    let opaque = image(ExtraSamples::Unspecified);
                    assert_pixels(opaque.file_with_noise(), expected, &format!("{opaque:?}"));
                }
            }
        }
    }

    #[test]
    fn every_compression_gives_the_same_pixels_as_the_image_crate() {
        let pixels = noise((WIDTH * HEIGHT * 3) as usize);
        for (name, compression) in [("LZW", Compression::Lzw), ("Deflate", Compression::Deflate(DeflateLevel::Fast)), ("PackBits", Compression::Packbits)] {
            for predictor in [Predictor::None, Predictor::Horizontal] {
                let mut file = std::io::Cursor::new(Vec::new());
                let mut encoder = TiffEncoder::new(&mut file).unwrap().with_compression(compression).with_predictor(predictor);
                encoder.write_image::<colortype::RGB8>(WIDTH, HEIGHT, &pixels).unwrap();
                assert_same_pixels(file.into_inner(), &format!("{name}, {predictor:?}"));
            }
        }

        //
        // JPEG is the only compression whose chunks are decoded as a whole. Each one is an image:
        //
        for layout in [Layout::Strips(HEIGHT), Layout::Strips(u32::MAX), Layout::Tiles(64, 32)] {
            let image = jpeg_image(layout);
            let (width, height) = match layout {
                Layout::Strips(rows) => (WIDTH, rows.min(HEIGHT)),
                Layout::Tiles(width, height) => (width, height),
            };

            let chunks: Vec<Vec<u8>> = image
                .chunk_bytes()
                .into_iter()
                .map(|bytes| {
                    let mut jpeg = Vec::new();
                    JpegEncoder::new(&mut jpeg).encode(&noise(bytes), width, height, ExtendedColorType::L8).unwrap();
                    jpeg
                })
                .collect();

            let chunks: Vec<&[u8]> = chunks.iter().map(Vec::as_slice).collect();
            assert_same_pixels(image.file(&chunks), &format!("JPEG, {layout:?}"));
        }
    }

    /// A gray image whose chunks are compressed as JPEG.
    fn jpeg_image(layout: Layout) -> TiffImage {
        TiffImage {
            further_tags: vec![(Tag::Compression, vec![u32::from(CompressionMethod::ModernJPEG.to_u16())])],
            ..TiffImage::gray(WIDTH, HEIGHT, layout)
        }
    }

    #[test]
    fn a_small_image_and_unusual_pixels_take_the_usual_route() {
        let usual = TiffImage::gray(WIDTH, HEIGHT, Layout::Strips(10));
        assert!(decode(usual.file_with_noise(), WIDTH).unwrap().is_none());
        assert!(decode(usual.file_with_noise(), WIDTH - 1).unwrap().is_some());

        let floating_point = TiffImage {
            bits: 32,
            samples: 3,
            color: PhotometricInterpretation::RGB,
            further_tags: vec![(Tag::SampleFormat, vec![u32::from(SampleFormat::IEEEFP.to_u16()); 3])],
            ..usual.clone()
        };

        assert!(decode(floating_point.file_with_noise(), LONGEST_EDGE).unwrap().is_none());

        //
        // Each color has strips of its own here, so there are three times as many of them:
        //
        let separate_colors = TiffImage {
            samples: 3,
            color: PhotometricInterpretation::RGB,
            further_tags: vec![(Tag::PlanarConfiguration, vec![u32::from(PlanarConfiguration::Planar.to_u16())])],
            ..usual.clone()
        };

        let strips = vec![noise((WIDTH * 10) as usize); HEIGHT.div_ceil(10) as usize * 3];
        let strips: Vec<&[u8]> = strips.iter().map(Vec::as_slice).collect();
        assert!(decode(separate_colors.file(&strips), LONGEST_EDGE).unwrap().is_none());

        let tiles_within_a_byte = TiffImage {
            bits: 1,
            layout: Layout::Tiles(20, 16),
            ..usual
        };

        assert!(decode(tiles_within_a_byte.file_with_noise(), LONGEST_EDGE).unwrap().is_none());
    }

    #[test]
    fn a_large_file_is_read_once_and_piece_by_piece() {
        for layout in [Layout::Strips(300), Layout::Tiles(256, 256)] {
            let image = TiffImage {
                samples: 3,
                color: PhotometricInterpretation::RGB,
                ..TiffImage::gray(3_000, 300, layout)
            };

            let file = image.file_with_noise();
            let file_bytes = file.len() as u64;
            let file = CountingFile::new(file);
            let counter = file.counter();
            assert!(decode_large_image(&mut FileSource::new(file).unwrap(), LONGEST_EDGE).unwrap().is_some());

            //
            // The start and the end of the file, where the decoder finds the tags, may be read twice:
            //
            assert!(counter.bytes.get() <= file_bytes + 256 * 1024, "{layout:?}: {} of {file_bytes} bytes", counter.bytes.get());
            assert!(counter.largest_read.get() <= 64 * 1024, "{layout:?}: {}", counter.largest_read.get());
        }
    }

    #[test]
    fn an_image_which_breaks_off_is_not_decodable() {
        let mut file = TiffImage::gray(WIDTH, HEIGHT, Layout::Strips(HEIGHT)).file_with_noise();
        file.truncate(file.len() / 2);
        assert_eq!(decode(file, LONGEST_EDGE).err().unwrap().code, ImageErrorCode::NotDecodable);
    }

    #[test]
    fn an_image_which_takes_too_long_or_too_much_memory_is_refused() {
        //
        // None of these images has any pixels in its file, they only claim their size. One which would
        // fit fails later, at its missing pixels:
        //
        let failure = |image: TiffImage, bytes_per_chunk: usize| {
            let chunk = vec![0; bytes_per_chunk];
            let chunks = vec![chunk.as_slice(); image.chunk_count()];
            decode(image.file(&chunks), LONGEST_EDGE).err().unwrap().code
        };

        let rgb = |width, height, layout| TiffImage {
            samples: 3,
            color: PhotometricInterpretation::RGB,
            ..TiffImage::gray(width, height, layout)
        };

        assert_eq!(failure(rgb(30_000, 30_000, Layout::Strips(1_000)), 0), ImageErrorCode::NotDecodable);
        assert_eq!(failure(rgb(30_000, 30_000, Layout::Strips(30_000)), 0), ImageErrorCode::TooManyPixels);
        assert_eq!(failure(rgb(32_000, 32_000, Layout::Strips(1_000)), 0), ImageErrorCode::TooManyPixels);
        assert_eq!(failure(rgb(30_000, 30_000, Layout::Tiles(1_024, 1_024)), 0), ImageErrorCode::NotDecodable);
        assert_eq!(failure(rgb(30_000, 30_000, Layout::Tiles(1_024, 16_384)), 0), ImageErrorCode::TooManyPixels);

        //
        // The decoder skips what a tile stores beyond the edge of the image, which takes time as well:
        //
        assert_eq!(failure(TiffImage::gray(WIDTH, HEIGHT, Layout::Tiles(i32::MAX as u32, 16)), 0), ImageErrorCode::TooManyPixels);

        //
        // The pixels of a JPEG strip are in memory twice, and its data come on top:
        //
        let jpeg = |height| TiffImage {
            width: 10_000,
            height,
            layout: Layout::Strips(height),
            ..jpeg_image(Layout::Strips(height))
        };

        assert_eq!(failure(jpeg(26_000), 2), ImageErrorCode::NotDecodable);
        assert_eq!(failure(jpeg(26_000), 10_000_000), ImageErrorCode::TooManyPixels);
        assert_eq!(failure(jpeg(28_000), 2), ImageErrorCode::TooManyPixels);
    }

    #[test]
    fn a_scan_with_more_pixels_than_fit_into_memory_is_scaled_down() {
        //
        // 30,000 x 20,000 pixels are more than the 512 MiB which the image crate may take up:
        //
        let image = TiffImage {
            bits: 1,
            ..TiffImage::gray(30_000, 20_000, Layout::Strips(500))
        };

        let strip = vec![0; 30_000 / 8 * 500];
        let decoded = decode(image.file(&[strip.as_slice(); 40]), 300).unwrap().unwrap();
        assert_eq!(decoded.image, DynamicImage::new_luma8(300, 200));
        assert_eq!((decoded.source_width, decoded.source_height), (30_000, 20_000));
    }
}