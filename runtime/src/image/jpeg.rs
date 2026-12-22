//! Reads JPEG images from the file piece by piece, and scales large ones down on the way.
//!
//! The JPEG decoder of the `image` crate loads the whole file into memory before it checks
//! anything, so a file of 500 MB takes up 500 MB, no matter which limit applies to its pixels.
//! `zune-jpeg`, which that decoder is built upon, can read the file piece by piece. Therefore, this
//! module uses `zune-jpeg` directly, with the settings of the `image` crate, so that both of them
//! return the same pixels.
//!
//! `zune-jpeg` can also decode an image at a half, a quarter, or an eighth of its size, without ever
//! holding all of its pixels. AI Studio needs no more than a few megapixels of any image, so this is
//! what makes a photo with 200 megapixels fit into the memory of a small computer.

use std::io::{Read, Seek};

use image::metadata::Orientation;
use image::{DynamicImage, GrayImage, RgbImage};
use zune_jpeg::errors::DecodeErrors;
use zune_jpeg::zune_core::colorspace::ColorSpace;
use zune_jpeg::zune_core::options::DecoderOptions;
use zune_jpeg::{ImageInfo, JpegDecoder, JpegScale, PlaneInfo};

use super::file_source::FileSource;
use super::{ImageErrorCode, ImageFailure, OrientedImage, ensure_decoding_memory};

/// The longest edge a JPEG image can have. `zune-jpeg` refuses far smaller images by default.
const MAX_JPEG_EDGE_PIXELS: usize = 65_535;

/// The sizes at which an image is decoded, starting with the smallest. `zune-jpeg` offers some more in
/// between, which would save little.
const SCALES: [JpegScale; 3] = [JpegScale::Eighth, JpegScale::Quarter, JpegScale::Half];

/// The decoder reading from a file of ours.
type FileDecoder<'source, R> = JpegDecoder<&'source mut FileSource<R>>;

/// Decodes the JPEG image in the source and turns it upright according to its EXIF orientation.
///
/// The image is scaled down while it is read, as far as its longest edge keeps the given number of
/// pixels. Grayscale images stay grayscale, and all others become RGB, CMYK images included. The
/// caller has to check the source for a failure afterward.
pub(super) fn decode_oriented<R: Read + Seek>(source: &mut FileSource<R>, needed_edge_pixels: u32) -> Result<OrientedImage, ImageFailure> {
    let mut decoder = new_decoder(source);
    let info = read_header(&mut decoder)?;
    let colors = match decoder.input_colorspace() {
        Some(ColorSpace::Luma) => ColorSpace::Luma,
        _ => ColorSpace::RGB,
    };

    decoder.set_options(decoder.options().jpeg_set_out_colorspace(colors));

    //
    // Everything which takes up memory follows from the header, so an image which needs too much
    // is refused before any of it is reserved:
    //
    let scale = smallest_sufficient_scale(&decoder, needed_edge_pixels);
    ensure_decoding_memory(decoding_bytes(&mut decoder, &info, scale).unwrap_or(u64::MAX))?;

    let (width, height, pixels) = decode_pixels(&mut decoder, &info, scale)?;
    let image = match colors {
        ColorSpace::Luma => GrayImage::from_raw(width, height, pixels).map(DynamicImage::ImageLuma8),
        _ => RgbImage::from_raw(width, height, pixels).map(DynamicImage::ImageRgb8),
    };

    let Some(image) = image else {
        return Err(ImageFailure::new(ImageErrorCode::NotDecodable, "The JPEG decoder returned fewer pixels than the image has."));
    };

    //
    // The decoder keeps its buffers for another call. Turning the image may need a second copy of
    // the pixels, so the buffers have to go first:
    //
    drop(decoder);

    let orientation = info.exif_data.as_deref().and_then(Orientation::from_exif_chunk).unwrap_or(Orientation::NoTransforms);
    Ok(OrientedImage::new(image, u32::from(info.width), u32::from(info.height), orientation))
}

/// Prepares a decoder with the settings of the `image` crate.
fn new_decoder<R: Read + Seek>(source: &mut FileSource<R>) -> FileDecoder<'_, R> {
    let options = DecoderOptions::default()
        .set_strict_mode(false)
        .set_max_width(MAX_JPEG_EDGE_PIXELS)
        .set_max_height(MAX_JPEG_EDGE_PIXELS);

    JpegDecoder::new_with_options(source, options)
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

/// The smallest size at which the longest edge still has the given number of pixels, or `None` when
/// only the full size does.
fn smallest_sufficient_scale<R: Read + Seek>(decoder: &FileDecoder<R>, needed_edge_pixels: u32) -> Option<JpegScale> {
    SCALES.into_iter().find(|scale| {
        decoder
            .scaled_dimensions(*scale)
            .is_some_and(|(width, height)| width.max(height) >= needed_edge_pixels as usize)
    })
}

/// Decodes the pixels at the given size and returns them together with their width and height.
fn decode_pixels<R: Read + Seek>(decoder: &mut FileDecoder<R>, info: &ImageInfo, scale: Option<JpegScale>) -> Result<(u32, u32, Vec<u8>), ImageFailure> {
    let Some(scale) = scale else {
        let pixels = decoder.decode().map_err(decoding_failure)?;
        return Ok((u32::from(info.width), u32::from(info.height), pixels));
    };

    let (Some((width, height)), Some(pixel_bytes)) = (decoder.scaled_dimensions(scale), decoder.scaled_output_buffer_size(scale)) else {
        return Err(ImageFailure::new(ImageErrorCode::NotDecodable, "The JPEG image cannot be decoded at a smaller size."));
    };

    let mut pixels = vec![0; pixel_bytes];
    decoder.decode_scaled_into(scale, &mut pixels).map_err(decoding_failure)?;
    Ok((width as u32, height as u32, pixels))
}

/// How many bytes the decoder takes up for this image: the pixels and what it buffers on the way.
///
/// The few rows the decoder works on at a time do not count. Returns `None` when the number is too
/// large to be stated.
fn decoding_bytes<R: Read + Seek>(decoder: &mut FileDecoder<R>, info: &ImageInfo, scale: Option<JpegScale>) -> Option<u64> {
    let planes = decoder.raw_output().layout()?;
    let pixel_bytes = match scale {
        None => decoder.output_buffer_size()? as u64,
        Some(scale) => (decoder.scaled_output_buffer_size(scale)? as u64).checked_add(scaled_plane_bytes(&planes, info, scale)?)?,
    };

    let bytes_per_coefficient = if info.sof.is_progressive() {
        2
    } else if !first_scan_holds_all_components(decoder, info) {
        4
    } else {
        return Some(pixel_bytes);
    };

    let coefficients: u64 = planes.iter().map(|plane| plane.byte_size as u64).sum();
    pixel_bytes.checked_add(coefficients.checked_mul(bytes_per_coefficient)?)
}

/// How many bytes the decoder takes up at most to put a scaled image together, before it writes the
/// pixels.
///
/// It keeps every color component on its own then, with two bytes for each sample, padded to whole
/// blocks. No component is larger than the scaled image.
fn scaled_plane_bytes(planes: &[PlaneInfo], info: &ImageInfo, scale: JpegScale) -> Option<u64> {
    let padded = |edge: u16, sampling_factor: Option<usize>| {
        let block_edge = 8 * sampling_factor?;
        Some((usize::from(edge).div_ceil(block_edge) * block_edge * scale.numerator()).div_ceil(scale.denominator()) as u64)
    };

    let width = padded(info.width, planes.iter().map(|plane| plane.horizontal_sampling_factor).max())?;
    let height = padded(info.height, planes.iter().map(|plane| plane.vertical_sampling_factor).max())?;
    width.checked_mul(height)?.checked_mul(2 * u64::from(info.components))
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
        decode_scaled(jpeg, u32::MAX).map(|decoded| decoded.image)
    }

    fn decode_scaled(jpeg: Vec<u8>, needed_edge_pixels: u32) -> Result<OrientedImage, ImageFailure> {
        let mut source = FileSource::new(CountingFile::new(jpeg)).unwrap();
        let image = decode_oriented(&mut source, needed_edge_pixels);
        assert!(source.into_failure().is_none());
        image
    }

    /// Where the pixels of two images of the same size differ first, so that a failing test does not
    /// print all of them.
    fn first_difference(left: &DynamicImage, right: &DynamicImage) -> Option<usize> {
        left.as_bytes().iter().zip(right.as_bytes()).position(|(left, right)| left != right)
    }

    /// How far the channels of two images of the same size are apart on average.
    fn mean_difference(left: &DynamicImage, right: &DynamicImage) -> f64 {
        let sum: u64 = left.as_bytes().iter().zip(right.as_bytes()).map(|(left, right)| u64::from(left.abs_diff(*right))).sum();
        sum as f64 / left.as_bytes().len() as f64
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
    fn every_kind_looks_the_same_when_it_is_scaled_down_while_reading() {
        for (kind, base64) in ALL_KINDS {
            let full = decode(file(base64)).unwrap();
            for (divisor, width, height) in [(2, 31, 22), (4, 16, 11), (8, 8, 6)] {
                let scaled = decode_scaled(file(base64), width).unwrap();
                assert_eq!((scaled.image.width(), scaled.image.height()), (width, height), "{kind}");
                assert_eq!((scaled.source_width, scaled.source_height), (61, 43), "{kind}");
                assert_eq!(scaled.image.color(), full.color(), "{kind}");

                //
                // Every pixel of the scaled image stands for a square of the full one. Only the
                // squares which lie completely within the image are compared:
                //
                let (width, height) = (56 / divisor, 40 / divisor);
                let expected = full.crop_imm(0, 0, 56, 40).thumbnail_exact(width, height);
                let difference = mean_difference(&scaled.image.crop_imm(0, 0, width, height), &expected);
                assert!(difference < 4.0, "{kind} at 1/{divisor} of its size: {difference}");
            }
        }
    }

    #[test]
    fn the_smallest_size_which_still_has_enough_pixels_is_used() {
        for (width, expected) in [
            (2_561, None),
            (5_118, None),
            (5_119, Some(JpegScale::Half)),
            (10_236, Some(JpegScale::Half)),
            (10_237, Some(JpegScale::Quarter)),
            (20_472, Some(JpegScale::Quarter)),
            (20_473, Some(JpegScale::Eighth)),
            (65_535, Some(JpegScale::Eighth)),
        ] {
            for (width, height) in [(width, 100), (100, width)] {
                let mut source = FileSource::new(CountingFile::new(with_claimed_size(file(BASELINE_JPEG), width, height))).unwrap();
                let mut decoder = new_decoder(&mut source);
                read_header(&mut decoder).unwrap();
                assert_eq!(smallest_sufficient_scale(&decoder, 2_560), expected, "{width} x {height}");
            }
        }
    }

    #[test]
    fn data_behind_the_image_is_not_read() {
        for (kind, base64) in ALL_KINDS {
            let mut jpeg = file(base64);
            jpeg.resize(jpeg.len() + 32 * 1024 * 1024, 0);

            let file = CountingFile::new(jpeg);
            let counter = file.counter();
            let mut source = FileSource::new(file).unwrap();
            assert!(decode_oriented(&mut source, u32::MAX).is_ok(), "{kind}");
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
        decode_oriented(&mut source, u32::MAX).unwrap();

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
            let mut decoder = new_decoder(&mut source);
            let info = read_header(&mut decoder).unwrap();
            assert_eq!(decoding_bytes(&mut decoder, &info, None), Some(expected), "{kind}");
        }
    }

    #[test]
    fn a_scaled_image_counts_with_its_own_size_and_what_the_decoder_buffers_for_it() {
        //
        // At half the size, the image has 31 x 22 pixels, and each of its three components is padded
        // to 32 x 24 samples of two bytes. The coefficients of the full size come on top when the
        // decoder has to buffer them.
        //
        let scaled = 31 * 22 * 3 + 3 * 32 * 24 * 2;
        let coefficients = 64 * 48 + 2 * 32 * 24;
        for (kind, base64, expected) in [
            ("baseline", BASELINE_JPEG, scaled),
            ("progressive", PROGRESSIVE_JPEG, scaled + 2 * coefficients),
            ("separate scans", SEPARATE_SCANS_JPEG, scaled + 4 * coefficients),
        ] {
            let mut source = FileSource::new(CountingFile::new(file(base64))).unwrap();
            let mut decoder = new_decoder(&mut source);
            let info = read_header(&mut decoder).unwrap();
            assert_eq!(decoding_bytes(&mut decoder, &info, Some(JpegScale::Half)), Some(expected), "{kind}");
        }
    }

    #[test]
    fn a_photo_with_200_megapixels_takes_up_little_memory() {
        let mut source = FileSource::new(CountingFile::new(with_claimed_size(file(BASELINE_JPEG), 16_320, 12_240))).unwrap();
        let mut decoder = new_decoder(&mut source);
        let info = read_header(&mut decoder).unwrap();
        let scale = smallest_sufficient_scale(&decoder, 2_560);
        let bytes = decoding_bytes(&mut decoder, &info, scale).unwrap();
        assert!(bytes < 120_000_000, "Decoding takes up {bytes} bytes.");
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