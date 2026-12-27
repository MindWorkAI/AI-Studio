//! The readers, one module for each kind of file. `stream_data` in `route` chooses among them.

pub(super) mod document;
pub(super) mod html;
pub(super) mod image;
pub(super) mod onenote;
pub(super) mod pdf;
pub(super) mod presentation;
pub(super) mod spreadsheet;
pub(super) mod text;