//! Reads JPEG images from the file piece by piece.
//!
//! The JPEG decoder of the `image` crate loads the whole file into memory before it checks
//! anything, so a file of 500 MB takes up 500 MB, no matter which limit applies to its pixels.
//! `zune-jpeg`, which that decoder is built upon, can read the file piece by piece. Therefore, this
//! module uses `zune-jpeg` directly, with the settings of the `image` crate, so that both of them
//! return the same pixels.

use std::io::{Read, Seek};

use image::metadata::Orientation;
use image::{DynamicImage, GrayImage, RgbImage};
use zune_jpeg::errors::DecodeErrors;
use zune_jpeg::zune_core::colorspace::ColorSpace;
use zune_jpeg::zune_core::options::DecoderOptions;
use zune_jpeg::{ImageInfo, JpegDecoder};

use super::file_source::FileSource;
use super::{ImageErrorCode, ImageFailure, ensure_decoding_memory};

/// The longest edge a JPEG image can have. `zune-jpeg` refuses far smaller images by default.
const MAX_JPEG_EDGE_PIXELS: usize = 65_535;

/// The decoder reading from a file of ours.
type FileDecoder<'source, R> = JpegDecoder<&'source mut FileSource<R>>;

/// Decodes the JPEG image in the source and turns it upright according to its EXIF orientation.
///
/// Grayscale images stay grayscale, and all others become RGB, CMYK images included. The caller
/// has to check the source for a failure afterward.
pub(super) fn decode_oriented<R: Read + Seek>(source: &mut FileSource<R>) -> Result<DynamicImage, ImageFailure> {
    let options = DecoderOptions::default()
        .set_strict_mode(false)
        .set_max_width(MAX_JPEG_EDGE_PIXELS)
        .set_max_height(MAX_JPEG_EDGE_PIXELS);

    let mut decoder = JpegDecoder::new_with_options(source, options);
    let info = read_header(&mut decoder)?;
    let colors = match decoder.input_colorspace() {
        Some(ColorSpace::Luma) => ColorSpace::Luma,
        _ => ColorSpace::RGB,
    };

    decoder.set_options(options.jpeg_set_out_colorspace(colors));

    //
    // Everything which takes up memory follows from the header, so an image which needs too much
    // is refused before any of it is reserved:
    //
    ensure_decoding_memory(decoding_bytes(&mut decoder, &info).unwrap_or(u64::MAX))?;

    let pixels = decoder.decode().map_err(decoding_failure)?;
    let (width, height) = (u32::from(info.width), u32::from(info.height));
    let image = match colors {
        ColorSpace::Luma => GrayImage::from_raw(width, height, pixels).map(DynamicImage::ImageLuma8),
        _ => RgbImage::from_raw(width, height, pixels).map(DynamicImage::ImageRgb8),
    };

    let Some(mut image) = image else {
        return Err(ImageFailure::new(ImageErrorCode::NotDecodable, "The JPEG decoder returned fewer pixels than the image has."));
    };

    let orientation = info.exif_data.as_deref().and_then(Orientation::from_exif_chunk);
    image.apply_orientation(orientation.unwrap_or(Orientation::NoTransforms));
    Ok(image)
}

/// Reads everything in front of the pixels.
fn read_header<R: Read + Seek>(decoder: &mut FileDecoder<R>) -> Result<ImageInfo, ImageFailure> {
    decoder.decode_headers().map_err(decoding_failure)?;
    match decoder.info() {
        //
        // A JPEG image may state its height behind its pixels. That is so rare that the image crate
        // does not decode such an image either:
        //
        Some(info) if info.height > 0 => Ok(info),
        _ => Err(ImageFailure::new(ImageErrorCode::NotDecodable, "The header of the JPEG image does not state its size.")),
    }
}

/// How many bytes the decoder takes up for this image: the pixels and what it buffers on the way.
///
/// The few rows the decoder works on at a time do not count. Returns `None` when the number is too
/// large to be stated.
fn decoding_bytes<R: Read + Seek>(decoder: &mut FileDecoder<R>, info: &ImageInfo) -> Option<u64> {
    let pixel_bytes = decoder.output_buffer_size()? as u64;
    let bytes_per_coefficient = if info.sof.is_progressive() {
        2
    } else if !first_scan_holds_all_components(decoder, info) {
        4
    } else {
        return Some(pixel_bytes);
    };

    let coefficients: u64 = decoder.raw_output().layout()?.iter().map(|plane| plane.byte_size as u64).sum();
    pixel_bytes.checked_add(coefficients.checked_mul(bytes_per_coefficient)?)
}

/// Whether the decoder can write the pixels while it reads the file.
///
/// Most JPEG images hold all color components side by side. Some hold one component after the other,
/// though, and then the decoder has to buffer all of them, as it does for a progressive image. It
/// does not tell so itself; `buffers_all_coefficients` does, once a version later than v0.5.17
/// brings it. Until then, we look at the header of the first scan ourselves. When in doubt, the
/// answer is no, which only makes us count too much memory.
fn first_scan_holds_all_components<R: Read + Seek>(decoder: &mut FileDecoder<R>, info: &ImageInfo) -> bool {
    //
    // The decoder stopped right behind that header: the marker, the length of what follows it, the
    // number of components, two bytes for each of them, and three more.
    //
    let mut header = vec![0; 8 + 2 * usize::from(info.components)];
    let header_length = header.len();
    let reader = decoder.inner_reader();
    if reader.rewind(header_length).is_err() || reader.read_exact_bytes(&mut header).is_err() {
        return false;
    }

    header[..5] == [0xFF, 0xDA, 0, header_length as u8 - 2, info.components]
}

fn decoding_failure(error: DecodeErrors) -> ImageFailure {
    ImageFailure::new(ImageErrorCode::NotDecodable, format!("The image could not be decoded: {error}"))
}

#[cfg(test)]
mod tests {
    use super::*;
    use super::super::file_source::tests::CountingFile;
    use base64::Engine as _;
    use base64::engine::general_purpose::STANDARD;
    use image::ImageFormat;
    use image::codecs::jpeg::JpegEncoder;

    //
    // The same picture of 61 x 43 pixels, made up of gradients and a red square, in every kind of
    // JPEG file which takes a way of its own through the decoder. The encoder of the image crate
    // writes the first kind only, so the files are kept here.
    //

    /// The usual kind: all components side by side, and the colors at half the resolution.
    const BASELINE_JPEG: &str = concat!(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAA0JCgsKCA0LCgsODg0PEyAVExISEyccHhcgLikxMC4pLSwzOko+MzZGNywtQFdBRkxO",
        "UlNSMj5aYVpQYEpRUk//2wBDAQ4ODhMREyYVFSZPNS01T09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09P",
        "T09PT09PT0//wAARCAArAD0DASIAAhEBAxEB/8QAGwABAQADAAMAAAAAAAAAAAAABAMBAgUABgf/xAAkEAABBAEEAwADAQAAAAAA",
        "AAADAAECYQQRITFREiJBEzJxof/EABoBAAIDAQEAAAAAAAAAAAAAAAMFAgQHAQb/xAAlEQACAgEDAwQDAAAAAAAAAAABAwACBBEh",
        "MQUScRMUQWGBkeH/2gAMAwEAAhEDEQA/APncAUrwBSXAFK8AUgi8gp8KMFJIwUlCx2fnZXiJoqxTIrQ7mOcdL2UF6jY+JAYKViC0",
        "C7acuzJowUtzC2jHbtM3v9PFufrT97QqXa2E54gUmQB68K4gUmQB68Kng32jOr569AFK0AUnQx6V4Y9KgKzNFZE50x+DNa0XcHj0",
        "kjx6Uxilh11np8LrgQmquzXT51+/EKMGjautHF5keTcfE8kW0/HHn662Fj0h9QywywRQ7Dnz/IPHdpuYcQKS4ijGPs7N/UoWPSwU",
        "TTltuzbLtsr2ie/kngRgp3cZzYY9K8MekqEW6V4RbpMAoTMVOMNDH0bV1mTNp4j5+ut5SeU5Rd9md9lUcW6SHJ6paxKkjQca/P4j",
        "ZNjyZAePSWLHpWHFuksUW6UcRQjKjjCyH4Q0b9n/AMXkMf14SNGcstW+pI4t48KoxxyXEngbCMlMIE//2Q==",
    );

    /// Holds the whole image coarsely first and refines it in further scans.
    const PROGRESSIVE_JPEG: &str = concat!(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAA0JCgsKCA0LCgsODg0PEyAVExISEyccHhcgLikxMC4pLSwzOko+MzZGNywtQFdBRkxO",
        "UlNSMj5aYVpQYEpRUk//2wBDAQ4ODhMREyYVFSZPNS01T09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09P",
        "T09PT09PT0//wgARCAArAD0DASIAAhEBAxEB/8QAGgABAQADAQEAAAAAAAAAAAAAAwIAAQQFBv/EABkBAAMBAQEAAAAAAAAAAAAA",
        "AAIDBAEGBf/aAAwDAQACEAMQAAAB+dtrASVbZbFtVJc7WyavPt7RzPPPcu+oU9GxE1XNo5rVKOYLe7grNrXKSxFTT//EABwQAQEB",
        "AQEAAwEAAAAAAAAAAAABEQISECAhQf/aAAgBAQABBQLGJEiRZ+SMYxOWJFiRjGM+JGfsjHl5TlOVTlOVjy8vPxOU5Y8/SIj+x//E",
        "ABsRAQEAAwADAAAAAAAAAAAAAAIAAQMRBBIh/9oACAEDAQE/AS7WGsdxB/bDjstPnegweWtxfYuGbDir/8QAHBEAAgIDAQEAAAAA",
        "AAAAAAAAAAECAxESEwQi/9oACAECAQE/AcisSJz1qZQzBy2PRbs9EO3lDJqWepv5gVRJT6TP/8QAGBAAAgMAAAAAAAAAAAAAAAAA",
        "ESAhMED/2gAIAQEABj8C2B4t/8QAHRABAQADAAIDAAAAAAAAAAAAAQAQESEgQTFRYf/aAAgBAQABPyEp5VSnMUxDTD8RhOYpXTL1",
        "thAHYhkA9MhsYhCP1kDofscQQS7UhCF7Q5f/2gAMAwEAAgADAAAAEFZCzhWkmGKJOv/EABwRAAICAgMAAAAAAAAAAAAAAAABESEQ",
        "cTFBYf/aAAgBAwEBPxA0VVPRImWVc47n3RBbJg4Zyxw5I//EAB8RAQACAgAHAAAAAAAAAAAAAAEAESExQVFhcYGR4f/aAAgBAgEB",
        "PxAlnLLz0r3iYYQJXcEHwb7/ACcyrogYwlRq+PiHEZdGCf/EAB4QAAICAwEAAwAAAAAAAAAAAAABEWEhQVExEHGh/9oACAEBAAE/",
        "EKyspKSkhZR60is5isrFP3AkUmHB0rOYrKyKr+IVLHOTzRWZQS+yoqKCgRGzbKioXiylgqKiJSxFGzbKCowa9fhyCuCuDGjwm8CO",
        "COCuEJzLYjQ//9k=",
    );

    /// Holds one color component after the other.
    const SEPARATE_SCANS_JPEG: &str = concat!(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAA0JCgsKCA0LCgsODg0PEyAVExISEyccHhcgLikxMC4pLSwzOko+MzZGNywtQFdBRkxO",
        "UlNSMj5aYVpQYEpRUk//2wBDAQ4ODhMREyYVFSZPNS01T09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09P",
        "T09PT09PT0//wAARCAArAD0DASIAAhEBAxEB/8QAGwAAAgIDAQAAAAAAAAAAAAAAAwQCBQABBgf/xAAkEAABBAEEAwADAQAAAAAA",
        "AAADAAECYQQRITFREiJBEzJxof/aAAgBAQAAPwDzuAKR4ApMDBSZGCk0MFIxBaBdtOXZlggUnIA9eFzsAUjwBSZFjs/OyPETRTgw",
        "UpmFtGO3amIFJyAPXhc9AFI0AUiTH4M1qCuxg0bV1BxeZHk3HxMiBSbiKMY+zs39VBDHpHhj0mB49JkePSkSLafjjz9dSFj0nRY9",
        "LRRNOW27Nsq2GPSPDHpMQx9G1dbkzaeI+frrY8ek2LHpHkPwho37P/iyGP68KthFukeEW6QpSeU5Rd9md9kUcW6TQ4t0mxRbpR0Z",
        "yy1b6mRxbx4X/8QAGAEAAwEBAAAAAAAAAAAAAAAAAgQFAwH/xAAlEQABBAIBAQkAAAAAAAAAAAABAAIDBBEhMQUSExRBYXGBkeH/",
        "2gAIAQIRAD8AxD0wyw1h2VTnn7uq8+mPvSTov0kA1GKpkOcrPqFsSOEDDoc+/wCLrrXhIe3yTwFQEQUGz1RziYoRgcZ8/hDUiCUk",
        "mNmYk8DQX//EABgBAQADAQAAAAAAAAAAAAAAAAUCAwcG/8QAIBEAAgICAgIDAAAAAAAAAAAAAQMAAgQREiEFcTFBYf/aAAgBAxEA",
        "PwCCnxnHS9lBeo6PqWpduwidXzNFZE6fC84EJqrhvX3v99SvHdrsxBTuRmYqcYsmx+TEqOMSUwgT/9k=",
    );

    /// Has one component only.
    const GRAYSCALE_JPEG: &str = concat!(
        "/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAA0JCgsKCA0LCgsODg0PEyAVExISEyccHhcgLikxMC4pLSwzOko+MzZGNywtQFdBRkxO",
        "UlNSMj5aYVpQYEpRUk//wAALCAArAD0BAREA/8QAGwAAAgIDAQAAAAAAAAAAAAAAAwQCBQABBgf/xAAkEAABBAEEAwADAQAAAAAA",
        "AAADAAECYQQRITFREiJBEzJxof/aAAgBAQAAPwDzuAKR4ApMDBSZGCk0MFIxBaBdtOXZlggUnIA9eFzsAUjwBSZFjs/OyPETRTgw",
        "UpmFtGO3amIFJyAPXhc9AFI0AUiTH4M1qCuxg0bV1BxeZHk3HxMiBSbiKMY+zs39VBDHpHhj0mB49JkePSkSLafjjz9dSFj0nRY9",
        "LRRNOW27Nsq2GPSPDHpMQx9G1dbkzaeI+frrY8ek2LHpHkPwho37P/iyGP68KthFukeEW6QpSeU5Rd9md9kUcW6TQ4t0mxRbpR0Z",
        "yy1b6mRxbx4X/9k=",
    );

    /// Has four components, as images for printing do.
    const CMYK_JPEG: &str = concat!(
        "/9j/7gAOQWRvYmUAZAAAAAAC/9sAQwANCQoLCggNCwoLDg4NDxMgFRMSEhMnHB4XIC4pMTAuKS0sMzpKPjM2RjcsLUBXQUZMTlJT",
        "UjI+WmFaUGBKUVJP/9sAQwEODg4TERMmFRUmTzUtNU9PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09PT09P",
        "T09PT09P/8AAFAgAKwA9BAERAAIRAQMRAQQRAP/EABsAAAIDAQEBAAAAAAAAAAAAAAQFAAIDBgcB/8QAMRAAAQIEBAUBBwUBAAAA",
        "AAAAAQACAwQREiExUWEFExQyQQYiQnGDkcLhNIGxwdHw/8QAGwEAAwEBAQEBAAAAAAAAAAAABAUGAwcCAQD/xAAwEQABAwIDBQYH",
        "AQEAAAAAAAABAAIDBBEFEiETIjFRYRQyQXGhwQZCgZGx0eFSgv/aAA4EAQACEQMRBAAAPwBJE4hPSDqQIzjBaKCGTg0aDT4KqdFC",
        "9tsoC1xjAYHyOkjaATyXAMgOYcAiZb1I6KKPcQfIKT1NIBwUnLhmQ8EbLo1nFrx3JLNBZCmksmcv4VxP18pTNEvPZ7JpL+ERBmaj",
        "NAujWzIbJ/w1uSLZHoK1TDBYC+rBHygn291+qWWiI5roYrgzhrga+2Q0fWv9Kr5jdPqliXCNZS/hZGPjmkcrd5aCNMoXauYmm3VV",
        "4JF2uqjzLxnpNkmmYNHXNwOoWUj7hT1TSgqCVpkEw9PyUbiRjh0xyuTb7l1a13GiWviDypjEnikLd297+ie+neBHivPrMcnk2+5d",
        "dWu40T5nBHtOM5X5f5Qb8NDvm9P6lBrm/wCPX+LoYXpTln9dX5X5WEtGwGKnntTbY2V+GwskY6YtaBXNPPh+n1kmPhoOWup/A+6F",
        "q2aBqa8QdZBgwRTElxHkUwH8lZGZ3R1UEEI1WX8KhmN0ilG8vWzTKF2pfGxqqkSLs0rbrzbpNkvjtrVeXPS2WO6nSbJv6Rba6d3s",
        "+5Zxm5KhfihmUxf9ey6P0jC5XV4Z2fcukWik10a5aXfa2pNAMyVJFhe4NaLkq7dFZL+HwA1tziA0CpJyAWMSdD4hLThkFcUtJ2Sl",
        "bE7jxPmfzbhfolMzM7yULMRxMzj4jSSytG4+B/1f3Xzqd0rqistki5fwrMiufW2pokxhllcdm0m3IXXzIBxTOCKszAVohTgSLr0g",
        "XJ9JshIoXkvQUjVOk2QUVqGkeg3sU6TZaSrKUQTygZI0fIyWWC2nJgtgmFDOJ7jpsn+CYWQ4Vc3Ad0c+vly8b6+a2dtxYIniEayA",
        "6UgdzsHuByGn+pZz3MNCm9VJdAOhS6CwtOIWjJkuNAcVOVLlmYkzlgSQAmUCLy4dK4nNPMMpnU0O+LOdr16D36XQkjbnRM20AoDU",
        "BEvKm86608Jf0myGiL4XoV7VOk2Q5bc6gWJJccrdSUK8KzZOpyWwbY3Qp3h2EHNtakaeA5+f6+/VfLroEQ5nLh2Qu45u0+CGijNP",
        "pp0E6NC9JsgYzc0nnlWDo1Ok2VZZpbV/0WeH0faZs7+431PL99PNCytyjRbwYJgsLgPaOA23RHU7p3O/eQWyW8LtTp6hbrqL0Ta3",
        "RYPXwlDuUtbotWMa1gIGJANVZUFJDHEyVrd4gG/09Pol0pJJClopSiyiIiQlCuClrdELFQEpKwcFLW6IOKlcxKyIUtbor0AhNpoq",
        "anaGUsYbyB++pS+TvFS1uiFidyBlJzLIgKWt0X//2Q==",
    );

    const ALL_KINDS: [(&str, &str); 5] = [
        ("baseline", BASELINE_JPEG),
        ("progressive", PROGRESSIVE_JPEG),
        ("separate scans", SEPARATE_SCANS_JPEG),
        ("grayscale", GRAYSCALE_JPEG),
        ("CMYK", CMYK_JPEG),
    ];

    fn file(base64: &str) -> Vec<u8> {
        STANDARD.decode(base64).unwrap()
    }

    /// Writes another size into the header, so that the image claims to be larger than it is.
    fn with_claimed_size(mut jpeg: Vec<u8>, width: u16, height: u16) -> Vec<u8> {
        let frame = jpeg.windows(2).position(|marker| marker == [0xFF, 0xC0] || marker == [0xFF, 0xC2]).unwrap();
        jpeg[frame + 5..frame + 7].copy_from_slice(&height.to_be_bytes());
        jpeg[frame + 7..frame + 9].copy_from_slice(&width.to_be_bytes());
        jpeg
    }

    fn decode(jpeg: Vec<u8>) -> Result<DynamicImage, ImageFailure> {
        let mut source = FileSource::new(CountingFile::new(jpeg)).unwrap();
        let image = decode_oriented(&mut source);
        assert!(source.into_failure().is_none());
        image
    }

    /// Where the pixels of two images of the same size differ first, so that a failing test does not
    /// print all of them.
    fn first_difference(left: &DynamicImage, right: &DynamicImage) -> Option<usize> {
        left.as_bytes().iter().zip(right.as_bytes()).position(|(left, right)| left != right)
    }

    /// Noise which compresses badly, encoded at the best quality.
    fn noise_jpeg(width: u32, height: u32) -> Vec<u8> {
        let mut state: u32 = 0x1234_5678;
        let pixels = (0..width * height * 3).map(|_| {
            state = state.wrapping_mul(1_664_525).wrapping_add(1_013_904_223);
            (state >> 24) as u8
        });

        let image = RgbImage::from_raw(width, height, pixels.collect()).unwrap();
        let mut jpeg = Vec::new();
        JpegEncoder::new_with_quality(&mut jpeg, 100).encode_image(&image).unwrap();
        jpeg
    }

    #[test]
    fn every_kind_gives_the_same_pixels_as_the_image_crate() {
        for (kind, base64) in ALL_KINDS {
            let expected = image::load_from_memory_with_format(&file(base64), ImageFormat::Jpeg).unwrap();
            let actual = decode(file(base64)).unwrap();
            assert_eq!((actual.width(), actual.height()), (61, 43), "{kind}");
            assert_eq!(actual.color(), expected.color(), "{kind}");
            assert_eq!(first_difference(&actual, &expected), None, "{kind}");
        }

        let noise = noise_jpeg(400, 300);
        let expected = image::load_from_memory_with_format(&noise, ImageFormat::Jpeg).unwrap();
        assert_eq!(first_difference(&decode(noise).unwrap(), &expected), None, "noise");
    }

    #[test]
    fn data_behind_the_image_is_not_read() {
        for (kind, base64) in ALL_KINDS {
            let mut jpeg = file(base64);
            jpeg.resize(jpeg.len() + 32 * 1024 * 1024, 0);

            let file = CountingFile::new(jpeg);
            let counter = file.counter();
            let mut source = FileSource::new(file).unwrap();
            assert!(decode_oriented(&mut source).is_ok(), "{kind}");
            assert!(counter.bytes.get() < 1024 * 1024, "{kind}: {} bytes were read.", counter.bytes.get());
        }
    }

    #[test]
    fn a_large_file_is_read_once_and_piece_by_piece() {
        let jpeg = noise_jpeg(1_600, 1_200);
        let file_bytes = jpeg.len() as u64;
        assert!(file_bytes > 4_000_000, "The file has only {file_bytes} bytes.");

        let file = CountingFile::new(jpeg);
        let counter = file.counter();
        let mut source = FileSource::new(file).unwrap();
        decode_oriented(&mut source).unwrap();

        assert!(counter.largest_read.get() <= 64 * 1024, "One read asked for {} bytes.", counter.largest_read.get());
        assert!(
            counter.bytes.get() * 10 <= file_bytes * 11,
            "{} bytes were read from a file of {file_bytes} bytes.",
            counter.bytes.get()
        );
    }

    #[test]
    fn the_buffers_of_the_decoder_count_as_memory() {
        //
        // The components are padded to whole blocks of 8 x 8 pixels: 64 x 48 for the brightness,
        // and 32 x 24 for each of the two colors.
        //
        let pixels = 61 * 43 * 3;
        let coefficients = 64 * 48 + 2 * 32 * 24;
        for (kind, base64, expected) in [
            ("baseline", BASELINE_JPEG, pixels),
            ("progressive", PROGRESSIVE_JPEG, pixels + 2 * coefficients),
            ("separate scans", SEPARATE_SCANS_JPEG, pixels + 4 * coefficients),
            ("CMYK", CMYK_JPEG, pixels),
        ] {
            let mut source = FileSource::new(CountingFile::new(file(base64))).unwrap();
            let mut decoder = JpegDecoder::new(&mut source);
            let info = read_header(&mut decoder).unwrap();
            assert_eq!(decoding_bytes(&mut decoder, &info), Some(expected), "{kind}");
        }
    }

    #[test]
    fn an_image_which_needs_too_much_memory_is_refused() {
        for (kind, base64, width, height) in [
            ("baseline", BASELINE_JPEG, 65_535, 65_535),
            ("progressive", PROGRESSIVE_JPEG, 65_535, 65_535),
            ("separate scans", SEPARATE_SCANS_JPEG, 65_535, 65_535),
            ("grayscale", GRAYSCALE_JPEG, 65_535, 65_535),
            ("CMYK", CMYK_JPEG, 65_535, 65_535),

            // The pixels alone would fit, but not together with the buffers of the decoder:
            ("progressive", PROGRESSIVE_JPEG, 12_000, 12_000),
            ("separate scans", SEPARATE_SCANS_JPEG, 10_000, 10_000),
        ] {
            let failure = decode(with_claimed_size(file(base64), width, height)).err().unwrap();
            assert_eq!(failure.code, ImageErrorCode::TooManyPixels, "{kind}");
        }
    }

    #[test]
    fn an_image_without_a_height_is_not_decodable() {
        let failure = decode(with_claimed_size(file(BASELINE_JPEG), 61, 0)).err().unwrap();
        assert_eq!(failure.code, ImageErrorCode::NotDecodable);
    }
}