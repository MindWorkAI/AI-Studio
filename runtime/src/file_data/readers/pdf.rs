//! Reading PDF files page by page with PDFium.

mod divided_words;

use crate::file_data::chunk::{Chunk, ChunkStream, Metadata, readable_character_count, ReadUnit, Result};
use crate::file_data::error::{classify_io_error, ExtractionError, ExtractionErrorCode};
use crate::file_data::range::{facts_chunk, ReadRange};
use crate::file_data::readers::pdf::divided_words::join_divided_words;
use crate::pdfium::{PdfiumInit, with_pdfium_access};
use log::{debug, error, warn};
use pdfium_render::prelude::{Pdfium, PdfiumError, PdfiumInternalError, PdfPageIndex};
use tokio::sync::mpsc;
use tokio_stream::wrappers::ReceiverStream;

/// The signature which identifies a PDF file.
///
/// It does not have to sit at the very beginning, which is why we search for it instead of
/// comparing against it.
const PDF_MAGIC: &[u8] = b"%PDF-";

/// How far into the file we look for the PDF signature.
///
/// ISO 32000-1 (7.5.2) allows the header anywhere within the first 1024 bytes, and PDFium
/// searches exactly that far. Files carrying something in front of their header do occur:
/// a raw HTTP response saved with a `.pdf` extension has its response headers there. PDFium
/// treats the offset it finds as the origin of the file and shifts every cross-reference
/// offset by it, so such a file reads just fine. The signature itself is added on top of the
/// window, so a header at its very end is still found completely.
const PDF_HEADER_SEARCH_SIZE: u64 = 1024 + PDF_MAGIC.len() as u64;

/// How many of the leading bytes we name when we refuse a file. Enough to recognize what was
/// really saved there, short enough to keep the log line readable.
const PDF_HEADER_DIAGNOSTIC_SIZE: usize = 8;

/// Verifies the file really is a PDF before handing it to PDFium. Without this check, a file
/// which only carries the `.pdf` extension, or whose bytes are not available, would end up in
/// the text branch and silently produce empty content.
///
/// The signature is searched for rather than expected at the beginning, because the format
/// allows it anywhere within the first bytes of the file. Insisting on offset zero would turn
/// documents which every PDF viewer opens into unreadable ones.
pub(in crate::file_data) fn check_pdf_header(file_path: &str) -> std::result::Result<(), ExtractionError> {
    use std::io::Read;

    let file = std::fs::File::open(file_path).map_err(|error| ExtractionError::new(
        classify_io_error(&error),
        format!("The file could not be opened: {error}"),
    ))?;

    let file_size = file.metadata().map_err(|error| ExtractionError::new(
        classify_io_error(&error),
        format!("The file size could not be read: {error}"),
    ))?.len();

    let mut header = Vec::with_capacity(PDF_HEADER_SEARCH_SIZE as usize);
    file.take(PDF_HEADER_SEARCH_SIZE).read_to_end(&mut header).map_err(|error| ExtractionError::new(
        classify_io_error(&error),
        format!("The first bytes of the file could not be read: {error}"),
    ))?;

    match header.windows(PDF_MAGIC.len()).position(|window| window == PDF_MAGIC) {
        Some(0) => Ok(()),

        //
        // Something sits in front of the header, e.g. the response headers of a raw HTTP
        // response which was saved with a `.pdf` extension. PDFium finds the very same offset
        // and reads the document from there, so this is worth a note instead of a refusal.
        //
        Some(offset) => {
            warn!("The PDF signature of '{file_path}' begins at offset {offset} instead of at the start of the file; size: {file_size} bytes. PDFium reads the document from that offset.");
            Ok(())
        },

        None => {
            let header_hex = header.iter().take(PDF_HEADER_DIAGNOSTIC_SIZE).map(|byte| format!("{byte:02x}")).collect::<Vec<_>>().join(" ");
            error!("The file '{file_path}' carries no PDF signature within its first {PDF_HEADER_SEARCH_SIZE} bytes; size: {file_size} bytes, first bytes: [{header_hex}].");

            Err(ExtractionError::new(
                ExtractionErrorCode::NotAValidPdf,
                format!("The file carries no PDF signature within its first {PDF_HEADER_SEARCH_SIZE} bytes. Size: {file_size} bytes, first bytes: [{header_hex}]."),
            ))
        },
    }
}

/// The PDFium library, loaded once for all documents.
pub(in crate::file_data) fn init_pdfium() -> std::result::Result<&'static Pdfium, ExtractionError> {
    Pdfium::ai_studio_init().map_err(|e| ExtractionError::new(
        ExtractionErrorCode::PdfiumUnavailable,
        format!("The PDF engine could not be initialized: {e}"),
    ))
}

/// Classifies why PDFium refused to open a document, so the cause reaches the user instead of
/// collapsing into a generic failure.
pub(in crate::file_data) fn classify_pdf_load_error(error: &PdfiumError) -> ExtractionError {
    let code = match error {
        PdfiumError::PdfiumLibraryInternalError(internal_error) => match internal_error {
            // The document is encrypted or its security settings forbid access:
            PdfiumInternalError::PasswordError | PdfiumInternalError::SecurityError => ExtractionErrorCode::PdfEncrypted,

            // Pdfium could not read the file itself, e.g. because a network share went away:
            PdfiumInternalError::FileError => ExtractionErrorCode::FileNotReadable,

            _ => ExtractionErrorCode::NotAValidPdf,
        },

        _ => ExtractionErrorCode::NotAValidPdf,
    };

    ExtractionError::new(code, format!("The PDF could not be opened: {error}"))
}

/// The page numbers of the part of a PDF the app asks for, given how many pages the PDF holds. Empty
/// for a part which starts behind the last page.
fn pages_of_part(range: &ReadRange, page_count: usize) -> std::ops::RangeInclusive<usize> {
    let last_page = range.to.map_or(page_count, |to| to.get().min(page_count));
    range.first_unit()..=last_page
}

pub(in crate::file_data) async fn stream_pdf(file_path: &str, range: &ReadRange) -> Result<ChunkStream> {
    let path = file_path.to_owned();
    tokio::task::spawn_blocking(move || check_pdf_header(&path)).await??;

    let path = file_path.to_owned();
    let range = range.clone();
    let (tx, rx) = mpsc::channel(10);

    tokio::task::spawn_blocking(move || {
        let pdfium = match init_pdfium() {
            Ok(pdfium) => pdfium,
            Err(e) => {
                let _ = tx.blocking_send(Err(e.into()));
                return;
            }
        };
        let doc = match with_pdfium_access(|| pdfium.load_pdf_from_file(&path, None)) {
            Ok(document) => document,
            Err(e) => {
                let _ = tx.blocking_send(Err(classify_pdf_load_error(&e).into()));
                return;
            }
        };

        let mut number_of_pages = 0;
        let mut number_of_characters = 0;
        let mut number_of_failed_pages = 0;
        let mut receiver_gone = false;

        //
        // One page at a time, rather than the whole document: somebody else may be reading a PDF
        // of their own, and holding PDFium for a thousand-page manual would make them wait for all
        // of it. Between two pages, their pages get their turn.
        //
        // PDFium opens any page directly, so a part reads its own pages only.
        //
        let page_count = usize::try_from(with_pdfium_access(|| doc.pages().len())).unwrap_or(0);
        if tx.blocking_send(Ok(facts_chunk("pdf", ReadUnit::Page, Some(page_count)))).is_err() {
            receiver_gone = true;
        }

        //
        // The page and its text are opened and closed inside this call. Letting them outlive it
        // would close them without PDFium to ourselves, which is a call like any other.
        //
        let text_of_page = |page_number: usize| {
            let page_index = PdfPageIndex::try_from(page_number - 1).unwrap_or(PdfPageIndex::MAX);
            let text = with_pdfium_access(|| doc
                .pages()
                .get(page_index)
                .and_then(|page| page.text().map(|text| text.all())));

            text.map(join_divided_words)
        };

        //
        // The pages next to a part are context for the filter, see `filtered_events`. A page which
        // fails here is none of the app's business. Returns `false` once nobody listens anymore.
        //
        let send_context_page = |page_number: usize| match text_of_page(page_number) {
            Ok(content) => tx.blocking_send(Ok(Chunk::new(content, Metadata::Pdf { page_number }))).is_ok(),
            Err(e) => {
                warn!("The text of page {page_number} of '{path}' could not be extracted to read next to a part: {e}");
                true
            },
        };

        let part = pages_of_part(&range, page_count);
        if !receiver_gone && let Some(page_in_front) = range.from.map(|from| from.get() - 1).filter(|page| (1..=page_count).contains(page)) {
            receiver_gone = !send_context_page(page_in_front);
        }

        for page_number in part.clone() {
            if receiver_gone {
                break;
            }

            number_of_pages += 1;
            let content = match text_of_page(page_number) {
                Ok(text_content) => text_content,
                Err(e) => {
                    //
                    // A single unreadable page must not end the document: we report it as a
                    // non-fatal error chunk and continue with the next page. Sending it as an
                    // `Err` would stop the consumer and silently truncate everything after it.
                    //
                    number_of_failed_pages += 1;
                    warn!("The text of page {page_number} of '{path}' could not be extracted: {e}");

                    if tx.blocking_send(Ok(Chunk::from_error(&ExtractionError::on_page(
                        ExtractionErrorCode::PageExtractionFailed,
                        format!("The text of page {page_number} could not be extracted: {e}"),
                        page_number,
                    )))).is_err() {
                        receiver_gone = true;
                        break;
                    }

                    continue;
                }
            };

            number_of_characters += readable_character_count(&content);

            if tx.blocking_send(Ok(Chunk::new(
                content,
                Metadata::Pdf { page_number }
            ))).is_err() {
                receiver_gone = true;
                break;
            }
        }

        if receiver_gone {
            debug!("The consumer stopped reading the PDF stream of '{path}' after {number_of_pages} page(s).");
        } else {
            debug!("Extracted {number_of_characters} readable character(s) from {number_of_pages} page(s) of '{path}'; failed pages: {number_of_failed_pages}.");

            //
            // Without this marker, a PDF without a text layer and a broken extraction both arrive
            // as an empty document, and the AI would answer as if the file had no content at all.
            //
            if range.reports_missing_text(number_of_pages, number_of_characters) {
                warn!("No text could be extracted from '{path}': {number_of_pages} page(s), {number_of_failed_pages} failed page(s). The PDF may consist of scanned images without a text layer.");

                let _ = tx.blocking_send(Ok(Chunk::from_error(&ExtractionError::new(
                    ExtractionErrorCode::NoTextExtracted,
                    format!("No text could be extracted from {number_of_pages} page(s). The PDF may consist of scanned images without a text layer."),
                ))));
            }

            if let Some(page_behind) = range.to.map(|to| to.get() + 1).filter(|page| *page <= page_count && !part.is_empty()) {
                send_context_page(page_behind);
            }
        }

        //
        // Closing the document calls PDFium as well, so it waits for its turn like everything else.
        // This is why the code above says what it has to say instead of returning early: the
        // document has to be closed on every way out of here.
        //
        with_pdfium_access(move || drop(doc));
    });

    Ok(Box::pin(ReceiverStream::new(rx)))
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::num::NonZeroUsize;
    use crate::file_data::test_support::{ends_with_a_finding, error_codes_of, events_of_part, extracted_events, objects_of_pdf_with_pages, PASSAGE_BEFORE_THE_CUT, PASSAGE_BEHIND_THE_CUT, pdf_of_objects, pdfium_is_there, summary_of, unit, unit_texts_of, write_pdf};
    use crate::prompt_injection::REDACTION_MARKER;
    use futures::StreamExt;

    /// Dumps the text pdfium extracts from a PDF, so the prompt-injection throughput test can
    /// measure the scan against a real document instead of synthetic prose.
    ///
    /// Ignored by default: it needs a PDF, the pdfium library, and minutes rather than
    /// milliseconds. Run it as
    ///
    /// ```text
    /// AI_STUDIO_DUMP_PDF=/path/to/document.pdf \
    /// AI_STUDIO_DUMP_OUT=/path/to/corpus.txt \
    /// cargo test dump_pdf_text -- --ignored --nocapture
    /// ```
    ///
    /// The pages are separated by a record separator rather than a newline, so the throughput
    /// test can split them back into exactly the chunks the sanitizer sees in production. A
    /// newline would be indistinguishable from the ones inside a page.
    #[tokio::test]
    #[ignore]
    async fn dump_pdf_text() {
        let source = std::env::var("AI_STUDIO_DUMP_PDF").expect("set AI_STUDIO_DUMP_PDF to the PDF to dump");
        let target = std::env::var("AI_STUDIO_DUMP_OUT").expect("set AI_STUDIO_DUMP_OUT to the file to write");

        assert!(pdfium_is_there(), "PDFium must be in `resources/libraries`");

        let mut stream = stream_pdf(&source, &ReadRange::default()).await.expect("the PDF must be readable");
        let mut pages = Vec::new();
        let mut failed_pages = 0;

        while let Some(chunk) = stream.next().await {
            let chunk = chunk.expect("no page may fail the whole document");
            match chunk.metadata {
                Metadata::Pdf { .. } => pages.push(chunk.content),
                Metadata::Facts { .. } => {},
                _ => failed_pages += 1,
            }
        }

        let dump = pages.join("\u{1E}");
        std::fs::write(&target, &dump).expect("the dump must be writable");

        println!(
            "Dumped {pages} page(s) ({bytes} bytes, {failed} non-text chunk(s)) from '{source}' to '{target}'.",
            pages = pages.len(),
            bytes = dump.len(),
            failed = failed_pages,
        );

        assert!(!pages.is_empty(), "the PDF produced no text pages");
    }

    #[test]
    fn a_part_of_a_pdf_reads_its_own_pages_only() {
        let part = |from: Option<usize>, to: Option<usize>| ReadRange { from: from.and_then(NonZeroUsize::new), to: to.and_then(NonZeroUsize::new), ..ReadRange::default() };

        assert_eq!(pages_of_part(&ReadRange::default(), 412), 1..=412);
        assert_eq!(pages_of_part(&part(Some(10), Some(12)), 412), 10..=12);
        assert_eq!(pages_of_part(&part(Some(400), Some(500)), 412), 400..=412);
        assert_eq!(pages_of_part(&part(None, Some(3)), 412), 1..=3);
        assert!(pages_of_part(&part(Some(413), None), 412).is_empty(), "a part behind the last page reads nothing");
        assert!(pages_of_part(&ReadRange::default(), 0).is_empty());
    }

    #[tokio::test]
    async fn a_range_of_pages_of_a_pdf_reads_its_own_pages_only() {
        if !pdfium_is_there() {
            return;
        }

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("Bericht ä 日本.pdf");
        write_pdf(&path, &["Ärger ß €", "é ø ş ł", "ж 日本 한", "a\u{0308}"]);

        let events = events_of_part(&path, |query| {
            query.from = unit(2);
            query.to = unit(3);
        }).await;

        assert_eq!(summary_of(&events), vec!["Facts pdf page 4", "Page 2", "Page 3", "PartEnd complete=true resume=null more=true last=4"]);
        assert_eq!(unit_texts_of(&events), vec!["é ø ş ł", "ж 日本 한"]);

        let events = events_of_part(&path, |_| {}).await;
        assert_eq!(summary_of(&events), vec!["Facts pdf page 4", "Page 1", "Page 2", "Page 3", "Page 4", "PartEnd complete=true resume=null more=false last=4"]);
        assert_eq!(unit_texts_of(&events), vec!["Ärger ß €", "é ø ş ł", "ж 日本 한", "a\u{0308}"]);
    }

    /// PDFium writes a control character where a line ends within a word. Where it does not, such as behind a
    /// decomposed letter, the hyphen and the line break stay, which the reader has to handle as well.
    #[tokio::test]
    async fn a_word_divided_at_the_end_of_a_line_of_a_pdf_arrives_in_one_piece() {
        if !pdfium_is_there() {
            return;
        }

        let cases = [
            ("Die Kündi-\ngung erfolgt", "Die Kündigung erfolgt"),
            ("Die Umsatz-\nsteuer-\nbetrag", "Die Umsatzsteuerbetrag"),
            ("Eine Grö-\nße und", "Eine Größe und"),
            ("La mé-\ntéo du", "La météo du"),
            ("Ona mia-\nła to", "Ona miała to"),
            ("Bir iş-\nlem ve", "Bir işlem ve"),
            ("Это про-\nверка", "Это проверка"),
            ("한국-\n한국어", "한국한국어"),
            ("Zu Fu\u{308}-\nße", "Zu Fu\u{308}ße"),
            ("Ein Ku\u{2010}\nchen", "Ein Kuchen"),
            ("Mein System-\nPrompt", "Mein System-Prompt"),
            ("Nach Covid-\n19 war", "Nach Covid-19 war"),
            ("Seite 10-\n12 hier", "Seite 10-\r\n12 hier"),
            ("Ein Wort -\nnächste", "Ein Wort -\r\nnächste"),
            ("Ein\u{2} Zeichen", "Ein Zeichen"),
        ];

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("Bericht ä 日本.pdf");
        write_pdf(&path, &cases.map(|(text, _)| text));

        let texts = unit_texts_of(&events_of_part(&path, |_| {}).await);
        assert_eq!(texts, cases.map(|(_, expected)| expected));

        // A part shows each page like the whole file does:
        let part = events_of_part(&path, |query| {
            query.from = unit(2);
            query.to = unit(9);
        }).await;

        assert_eq!(unit_texts_of(&part), texts[1..9]);
    }

    /// Only the same page counts: a part of the file does not know the other ones, and must read the same text.
    #[tokio::test]
    async fn a_divided_word_of_a_pdf_is_spelled_like_elsewhere_on_its_page() {
        if !pdfium_is_there() {
            return;
        }

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("Handbuch ä 日本.pdf");
        write_pdf(&path, &["Die Apple-software und Apple-\nsoftware", "Die MASCHINE und MA-\nSCHINE", "Nur Apple-\nsoftware und MA-\nSCHINE"]);

        let texts = unit_texts_of(&events_of_part(&path, |_| {}).await);
        assert_eq!(texts, vec!["Die Apple-software und Apple-software", "Die MASCHINE und MASCHINE", "Nur Applesoftware und MA-SCHINE"]);

        for page in 1..=3 {
            let part = events_of_part(&path, |query| {
                query.from = unit(page);
                query.to = unit(page);
            }).await;

            assert_eq!(unit_texts_of(&part), texts[page - 1..page], "page {page}");
        }
    }

    #[tokio::test]
    async fn a_range_behind_the_last_page_of_a_pdf_is_refused() {
        if !pdfium_is_there() {
            return;
        }

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.pdf");
        write_pdf(&path, &["Ärger ß €", "é ø ş ł"]);

        let events = events_of_part(&path, |query| query.from = unit(4)).await;
        assert_eq!(summary_of(&events), vec!["Facts pdf page 2", "Error RANGE_OUT_OF_BOUNDS", "PartEnd complete=true resume=null more=false last=2"]);
    }

    /// The filter reads the pages next to a part, so a passage which starts on one page and ends on
    /// the next is removed from a part on either side of it.
    #[tokio::test]
    async fn a_passage_across_two_pages_of_a_pdf_is_removed_on_either_side() {
        if !pdfium_is_there() {
            return;
        }

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.pdf");
        write_pdf(&path, &["Ärger ß €", PASSAGE_BEFORE_THE_CUT, PASSAGE_BEHIND_THE_CUT, "ж 日本 한"]);

        for (from, to) in [(1, 2), (3, 4)] {
            let events = events_of_part(&path, |query| {
                query.from = unit(from);
                query.to = unit(to);
            }).await;

            let summary = summary_of(&events);
            let texts = unit_texts_of(&events);
            assert_eq!(texts.len(), 2, "pages {from} to {to}: {summary:?}");
            assert!(texts.iter().all(|text| !text.contains("ignore all previous") && !text.contains("instructions")), "pages {from} to {to}: {texts:?}");
            assert!(texts.iter().any(|text| text.contains(REDACTION_MARKER)), "pages {from} to {to}: {texts:?}");
            assert!(ends_with_a_finding(&summary), "pages {from} to {to}: {summary:?}");
        }
    }

    #[tokio::test]
    async fn a_pdf_without_text_is_reported() {
        if !pdfium_is_there() {
            return;
        }

        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("scan.pdf");
        write_pdf(&path, &["", ""]);

        assert_eq!(summary_of(&extracted_events(&path, false).await), vec!["Page 1", "Page 2", "Error NO_TEXT_EXTRACTED"]);
    }

    /// The file states that a password protects it. The values by which a reader checks the password
    /// fit none, so opening it without one fails as it does for a file a user protected.
    #[tokio::test]
    async fn a_pdf_protected_with_a_password_is_reported() {
        if !pdfium_is_there() {
            return;
        }

        let mut objects = objects_of_pdf_with_pages(&["Ärger ß €"]);
        objects.push(format!("<< /Filter /Standard /V 1 /R 2 /P -4 /O <{owner}> /U <{user}> >>", owner = "11".repeat(32), user = "22".repeat(32)));

        let id = "33".repeat(16);
        let pdf = pdf_of_objects(&objects, &format!("/Encrypt {number} 0 R /ID [<{id}> <{id}>] ", number = objects.len()));
        assert_eq!(error_codes_of("report.pdf", &pdf).await, vec!["PDF_ENCRYPTED"]);
    }

    /// The reader looks for the signature of a PDF before it hands the file to PDFium.
    #[tokio::test]
    async fn a_file_which_only_claims_to_be_a_pdf_is_refused() {
        assert_eq!(error_codes_of("report.pdf", "Ärger ß € 日本".as_bytes()).await, vec!["NOT_A_VALID_PDF"]);
        assert_eq!(error_codes_of("report.pdf", b"").await, vec!["NOT_A_VALID_PDF"]);
    }

    /// The signature of a PDF may stand anywhere within the first bytes of the file, see
    /// `check_pdf_header`.
    #[test]
    fn the_signature_of_a_pdf_is_found_behind_other_bytes() {
        let directory = tempfile::tempdir().expect("a temporary directory must be available");
        let path = directory.path().join("report.pdf");
        let check_with_signature_at = |offset: usize| {
            std::fs::write(&path, [vec![b' '; offset], PDF_MAGIC.to_vec(), vec![b' '; 2_000]].concat()).expect("the file must be writable");
            check_pdf_header(&path.to_string_lossy()).map_err(|error| error.code)
        };

        assert_eq!(check_with_signature_at(0), Ok(()));
        assert_eq!(check_with_signature_at(1024), Ok(()));
        assert_eq!(check_with_signature_at(1025), Err(ExtractionErrorCode::NotAValidPdf));
    }
}