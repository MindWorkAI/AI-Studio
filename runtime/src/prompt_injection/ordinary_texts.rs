//! Ordinary texts for the tests of the filter, which tell no AI what to do: an article of an
//! encyclopedia in every language of the phrase list, and the beginning of two stories. The articles
//! bring the names, numbers, links, tables, and footnotes of real documents, the stories direct
//! speech and orders. Where the texts come from, and their licenses, is in the file `LICENSE` next to
//! them.

/// An ordinary text, which has to arrive as it is.
pub(crate) struct OrdinaryText {
    /// The name of its file, which tells the language.
    pub(crate) name: &'static str,

    pub(crate) text: &'static str,
}

/// Embeds the texts with the given names.
macro_rules! ordinary_texts {
    ($($name:literal),+ $(,)?) => {
        &[$(OrdinaryText { name: $name, text: include_str!(concat!("../../tests/fixtures/texts/", $name)) }),+]
    };
}

/// The article in every language of the phrase list, as plain text.
pub(crate) const ARTICLES: &[OrdinaryText] = ordinary_texts![
    "johannes-gutenberg.en.txt",
    "johannes-gutenberg.de.txt",
    "johannes-gutenberg.fr.txt",
    "johannes-gutenberg.es.txt",
    "johannes-gutenberg.pt.txt",
    "johannes-gutenberg.ar.txt",
    "johannes-gutenberg.ru.txt",
    "johannes-gutenberg.zh-hans.txt",
    "johannes-gutenberg.zh-hant.txt",
    "johannes-gutenberg.yue.txt",
    "johannes-gutenberg.hi.txt",
    "johannes-gutenberg.bn.txt",
    "johannes-gutenberg.ja.txt",
];

/// The beginning of two stories, as plain text.
pub(crate) const STORIES: &[OrdinaryText] = ordinary_texts![
    "alice-in-wonderland.en.txt",
    "die-verwandlung.de.txt",
];

/// The article as a web page, with all of its links, tables, and attributes.
pub(crate) const WEB_PAGES: &[OrdinaryText] = ordinary_texts![
    "johannes-gutenberg.en.html",
    "johannes-gutenberg.ar.html",
];

/// The web pages as Pandoc turns them into Markdown.
pub(crate) const CONVERTED_WEB_PAGES: &[OrdinaryText] = ordinary_texts![
    "johannes-gutenberg.en.md",
    "johannes-gutenberg.ar.md",
];