//! Reading images, as Base64 in segments.

use crate::file_data::chunk::{Chunk, ChunkStream, IMAGE_SEGMENT_SIZE_IN_CHARS, Metadata, Result};
use async_stream::stream;
use base64::{Engine as _, engine::general_purpose};

/// How many bytes of an image fill one segment. Base64 turns three bytes into four characters, so
/// a segment of this many bytes fills `IMAGE_SEGMENT_SIZE_IN_CHARS` exactly and needs no padding.
const IMAGE_SEGMENT_SIZE_IN_BYTES: usize = IMAGE_SEGMENT_SIZE_IN_CHARS / 4 * 3;

pub(in crate::file_data) async fn chunk_image(file_path: &str) -> Result<ChunkStream> {
    let data = tokio::fs::read(file_path).await?;
    let base64 = general_purpose::STANDARD.encode(&data);

    let stream = stream! {
        yield Ok(Chunk::new(
            base64,
            Metadata::Image {},
        ));
    };

    Ok(Box::pin(stream))
}

/// Encodes what a reader yields as base64 segments of `IMAGE_SEGMENT_SIZE_IN_CHARS`, reading only as
/// much as one segment needs, and hands each to `send` together with its index and whether it is the
/// last one. Stops as soon as `send` returns `false`.
///
/// The segments add up to the encoding of the whole data: every segment but the last encodes a
/// multiple of three bytes and therefore carries no padding.
pub(super) fn for_each_base64_segment(mut reader: impl std::io::Read, mut send: impl FnMut(String, usize, bool) -> bool) -> std::io::Result<()> {
    let mut current = read_image_segment(&mut reader)?;
    let mut index = 0;
    while !current.is_empty() {
        // Reading one segment ahead is what tells the last segment as such:
        let next = read_image_segment(&mut reader)?;
        if !send(general_purpose::STANDARD.encode(&current), index, next.is_empty()) {
            return Ok(());
        }

        current = next;
        index += 1;
    }

    Ok(())
}

/// Reads the bytes of the next image segment, fewer only at the end of the data.
fn read_image_segment(reader: &mut impl std::io::Read) -> std::io::Result<Vec<u8>> {
    use std::io::Read;

    let mut segment = Vec::with_capacity(IMAGE_SEGMENT_SIZE_IN_BYTES);
    reader.take(IMAGE_SEGMENT_SIZE_IN_BYTES as u64).read_to_end(&mut segment)?;
    Ok(segment)
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::file_data::test_support::{error_codes_of, extracted_events, noisy_png};

    /// Reads data through `for_each_base64_segment` and returns every segment with its index and
    /// whether it was marked as the last one.
    fn base64_segments_of(data: &[u8]) -> Vec<(String, usize, bool)> {
        let mut segments = Vec::new();
        for_each_base64_segment(std::io::Cursor::new(data), |content, index, is_end| {
            segments.push((content, index, is_end));
            true
        }).expect("reading from memory cannot fail");

        segments
    }

    /// An image is read one segment at a time, and the segments add up to the encoding of the whole
    /// image, with only the last one marked as such.
    #[test]
    fn the_segments_of_an_image_add_up_to_its_whole_encoding() {
        let data: Vec<u8> = (0..IMAGE_SEGMENT_SIZE_IN_BYTES * 2 + 5).map(|index| (index % 251) as u8).collect();
        let segments = base64_segments_of(&data);

        assert_eq!(segments.iter().map(|(content, _, _)| content.len()).collect::<Vec<_>>(), vec![IMAGE_SEGMENT_SIZE_IN_CHARS, IMAGE_SEGMENT_SIZE_IN_CHARS, 8]);
        assert_eq!(segments.iter().map(|&(_, index, is_end)| (index, is_end)).collect::<Vec<_>>(), vec![(0, false), (1, false), (2, true)]);
        assert_eq!(segments.into_iter().map(|(content, _, _)| content).collect::<String>(), general_purpose::STANDARD.encode(&data));
    }

    /// An image which fills exactly one segment is its own last segment, and an empty one sends
    /// nothing at all.
    #[test]
    fn an_image_of_one_segment_ends_there_and_an_empty_one_sends_nothing() {
        let segments = base64_segments_of(&[7; IMAGE_SEGMENT_SIZE_IN_BYTES]);
        assert_eq!(segments.len(), 1);
        assert_eq!((segments[0].0.len(), segments[0].2), (IMAGE_SEGMENT_SIZE_IN_CHARS, true));

        assert!(base64_segments_of(&[]).is_empty());
    }

    /// Once the app stopped listening, the rest of the image is not read anymore.
    #[test]
    fn the_segments_of_an_image_stop_once_nobody_listens() {
        let mut calls = 0;
        for_each_base64_segment(std::io::Cursor::new(vec![0; IMAGE_SEGMENT_SIZE_IN_BYTES * 3]), |_, _, _| {
            calls += 1;
            false
        }).expect("reading from memory cannot fail");

        assert_eq!(calls, 1);
    }

    #[tokio::test]
    async fn an_image_arrives_whole_when_the_app_asks_for_images() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("photo ä 日本.png");
        let png = noisy_png();
        std::fs::write(&path, &png).expect("the image must be writable");

        let events = extracted_events(&path, true).await;
        assert_eq!(events.len(), 1, "got: {events:?}");
        assert!(events[0]["metadata"].get("Image").is_some(), "got: {}", events[0]["metadata"]);
        assert_eq!(events[0]["content"], general_purpose::STANDARD.encode(&png));
    }

    #[tokio::test]
    async fn an_image_is_refused_when_the_app_asks_for_no_images() {
        assert_eq!(error_codes_of("photo.png", &noisy_png()).await, vec!["UNSUPPORTED"]);
    }
}