//! Reading files: the text of a file as the AI receives it, the outline of a file, and the search in a
//! file.
//!
//! Every reader yields the same kind of chunk, whatever the format of the file is, see `chunk`. The
//! route `extract_data` in `pipeline` takes the chunks of the reader, passes their text through the
//! prompt-injection filter, and sends them to the app:
//!
//! - `query` and `range`: what the app asks for, and which chunks are part of it.
//! - `route`: finds the reader of a file, from its content and its extension.
//! - `readers`: one module for each kind of file.
//! - `pipeline` and `budget`: the way from a reader to the app, through the filter, up to the number of
//!   characters the app takes.
//! - `formulas`: the formulas of a workbook, which come along only when the app asks for them.
//! - `outline` and `search`: the other two routes, which use the same readers.

mod budget;
mod chunk;
mod error;
mod formulas;
pub mod outline;
pub mod phrases;
mod pipeline;
mod query;
mod range;
mod readers;
mod route;
pub mod search;

#[cfg(test)]
mod filter_tests;

#[cfg(test)]
mod test_support;

pub use error::{ExtractionError, ExtractionErrorCode};
pub use pipeline::extract_data;
pub(crate) use readers::presentation::push_presentation_metadata_field;
pub(crate) use route::is_executable_content;