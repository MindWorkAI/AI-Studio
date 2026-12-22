//! Reading web pages as Markdown with Pandoc.

use crate::file_data::chunk::{Chunk, ChunkStream, Metadata, Result};
use crate::file_data::error::{ExtractionError, ExtractionErrorCode};
use crate::pandoc::PandocProcessBuilder;
use async_stream::stream;
use log::{debug, warn};

pub(in crate::file_data) const TO_MARKDOWN: &str = "markdown";

/// Pandoc's markup-free output format. We do not use it as content, only to find out whether a
/// conversion produced any readable text at all.
const PANDOC_PLAIN: &str = "plain";

pub(in crate::file_data) const HTML: &str = "html";

/// How large an HTML file may be, in bytes.
///
/// Pandoc reads the file whole and builds the tree of the whole document, which takes several times
/// its size in memory, so it cannot be read piece by piece. The limit is the one the .NET app sets for
/// formats which it holds in memory whole, `DocumentMemoryBudget.LARGEST_TEXT_SIZE`.
pub(in crate::file_data) const MAX_HTML_FILE_SIZE: u64 = 512 * 1024 * 1024;

pub(in crate::file_data) async fn convert_with_pandoc(
    file_path: &str,
    from: &str,
    to: &str,
) -> Result<ChunkStream> {
    let output = PandocProcessBuilder::new()
        .with_input_file(file_path)
        .with_input_format(from)
        .with_output_format(to)
        .build()
        .command.output().await?;

    let exit_code = output.status.code();
    let stderr_text = String::from_utf8_lossy(&output.stderr).trim().to_string();
    debug!("Pandoc converted '{file_path}' from '{from}' to '{to}': exit={exit_code:?}, {stdout_length} byte(s) of output.", stdout_length = output.stdout.len());

    if !stderr_text.is_empty() {
        warn!("Pandoc reported while converting '{file_path}': {stderr_text}");
    }

    if !output.status.success() {
        return Err(ExtractionError::new(
            ExtractionErrorCode::Internal,
            format!("Pandoc failed with exit code {exit_code:?}: {stderr_text}"),
        ).into());
    }

    let content = String::from_utf8(output.stdout).map_err(|e| ExtractionError::new(
        ExtractionErrorCode::Internal,
        format!("The output of Pandoc was not valid UTF-8: {e}"),
    ))?;

    //
    // Pandoc succeeded, yet nothing came out. Passing that on as content would hand an empty
    // document to the AI, which is exactly what this whole path must not do.
    //
    if content.trim().is_empty() || !pandoc_found_readable_text(file_path, from, &content).await {
        return Err(ExtractionError::new(
            ExtractionErrorCode::NoTextExtracted,
            format!("Pandoc read the file without finding any readable text{separator}{stderr_text}", separator = if stderr_text.is_empty() { "." } else { ": " }),
        ).into());
    }

    let stream = stream! {
        yield Ok(Chunk::new(
            content,
            Metadata::Document {
                page_number: None,
                page_is_exact: false,
                image: None,
            }
        ));
    };

    Ok(Box::pin(stream))
}

/// Decides whether a conversion produced actual text rather than just structure.
///
/// HTML is the one input where markup can masquerade as content: a page which builds its text with
/// scripts converts into nothing but fenced divs and class names. That looks like content, yet it
/// says nothing, and the AI would be asked to work with it. Pandoc's plain output settles the
/// question, because it carries no markup at all. Documents such as `.docx` carry their text
/// statically, so the check above is enough for them and they are spared the extra conversion.
async fn pandoc_found_readable_text(file_path: &str, from: &str, content: &str) -> bool {
    if from != HTML {
        return true;
    }

    let output = PandocProcessBuilder::new()
        .with_input_file(file_path)
        .with_input_format(from)
        .with_output_format(PANDOC_PLAIN)
        .build()
        .command.output().await;

    match output {
        Ok(output) if output.status.success() => {
            let has_text = !String::from_utf8_lossy(&output.stdout).trim().is_empty();
            if !has_text {
                warn!("'{file_path}' converted into {length} character(s) of pure structure without any readable text.", length = content.trim().len());
            }

            has_text
        },

        //
        // We could not find out, so we do not claim the file is empty. The content we already have
        // is the better answer than an error we cannot justify.
        //
        Ok(output) => {
            warn!("Could not check '{file_path}' for readable text, Pandoc exited with {code:?}.", code = output.status.code());
            true
        },

        Err(e) => {
            warn!("Could not check '{file_path}' for readable text: {e}");
            true
        },
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::file_data::test_support::{error_codes_of, events_of_part, extracted_events, summary_of, summary_of_part, unit, unit_texts_of};

    /// Pandoc would hold an HTML file this large in memory whole, and its tree on top, so the file is
    /// refused before Pandoc starts. A Pandoc which started would fail differently, or not at all.
    #[tokio::test]
    async fn an_html_file_too_large_for_pandoc_is_refused() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("archive.html");
        std::fs::write(&path, "<!DOCTYPE html><html><body><p>Hello</p></body></html>").expect("the file must be writable");

        // The file grows without taking space on most disks, since nothing is written:
        let file = std::fs::OpenOptions::new().write(true).open(&path).expect("the file must be writable");
        file.set_len(MAX_HTML_FILE_SIZE + 1).expect("the file must be able to grow");
        drop(file);

        let codes: Vec<String> = extracted_events(&path, false).await.iter()
            .filter_map(|event| event["metadata"].get("Error").map(|error| error["code"].as_str().expect("an error must carry its code").to_string()))
            .collect();

        assert_eq!(codes, vec!["FILE_TOO_LARGE"]);
    }

    /// A web page has neither pages nor lines, so a part of it can only start behind a number of
    /// characters.
    #[tokio::test]
    async fn a_web_page_is_not_read_in_ranges_of_units() {
        let summary = summary_of_part("page.html", "<!DOCTYPE html><html><body><p>Hallo</p></body></html>", |query| query.from = unit(2)).await;
        assert_eq!(summary, vec!["Error RANGE_NOT_SUPPORTED"]);
    }

    /// Lets the tests find Pandoc: the one in the data directory which `AI_STUDIO_TEST_DATA_DIRECTORY`
    /// names, or without it, the one the system has installed.
    fn use_pandoc_of_test() {
        let data_directory = std::env::var("AI_STUDIO_TEST_DATA_DIRECTORY")
            .unwrap_or_else(|_| std::env::temp_dir().join("ai-studio-test-without-data").to_string_lossy().to_string());

        crate::environment::DATA_DIRECTORY.get_or_init(|| data_directory);
    }

    /// The tests which read a web page need Pandoc, see `use_pandoc_of_test`, so they run only when
    /// asked for: `cargo test pandoc -- --include-ignored`.
    #[tokio::test]
    #[ignore]
    async fn pandoc_turns_a_web_page_into_markdown() {
        use_pandoc_of_test();
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("Seite ä 日本.html");
        let page = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Titel</title></head><body><h1>Ärger ß €</h1><p>é ø ş ł <strong>ж 日本 한</strong> a\u{0308}</p></body></html>";
        std::fs::write(&path, page).expect("the web page must be writable");

        let events = events_of_part(&path, |_| {}).await;
        assert_eq!(summary_of(&events), vec!["Facts html character null", "Page null", "PartEnd complete=true resume=null more=false last=null"]);
        assert_eq!(unit_texts_of(&events), vec!["# Ärger ß €\n\né ø ş ł **ж 日本 한** a\u{0308}\n"]);
    }

    /// A page which builds its text with scripts converts into structure without any text, which must
    /// not reach the AI as the content of the page.
    #[tokio::test]
    #[ignore]
    async fn pandoc_finds_no_text_in_a_web_page_of_scripts() {
        use_pandoc_of_test();
        let page = "<!DOCTYPE html><html><body><div id=\"app\" class=\"root\"><div class=\"menu\"></div></div><script>start();</script></body></html>";
        assert_eq!(error_codes_of("app.html", page.as_bytes()).await, vec!["NO_TEXT_EXTRACTED"]);
    }
}