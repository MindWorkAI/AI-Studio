//! Joining the words which the end of a line divides, see `join_divided_words`.

use regex::Regex;
use std::sync::LazyLock;
use unicode_normalization::char::is_combining_mark;

/// The control character which PDFium writes for a hyphen and the line break behind it.
const DIVISION_MARK: &str = "\u{2}";

/// Matches the end of a line at a hyphen, whether PDFium took it for the end of a divided word or not.
static DIVISION: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new(r"\x{0002}|[-\x{2010}\x{00AD}][ \t]*\r?\n[ \t]*").expect("the pattern for divided words must compile")
});

/// Returns the text of a page with its divided words in one piece.
///
/// Where a line ends at a hyphen within a word, PDFium writes a control character for the hyphen and the line
/// break. Behind the dots of a decomposed `ü`, and for any hyphen but the one of the keyboard, it leaves both.
///
/// Every page is read for itself, so a part of a file holds the same text as the whole file, and the positions
/// of a search fit both. A word which goes on on the next page stays divided.
pub(super) fn join_divided_words(text: String) -> String {
    if !DIVISION.is_match(&text) {
        return text;
    }

    let mut joined = String::with_capacity(text.len());
    let mut copied_to = 0;
    for division in DIVISION.find_iter(&text) {
        joined.push_str(&text[copied_to..division.start()]);
        copied_to = division.end();

        let link = link_between(&joined, division.as_str(), &text[copied_to..]);
        joined.push_str(link);
    }

    joined.push_str(&text[copied_to..]);
    joined
}

/// Returns what stands between the two parts of a text which the given division parts.
///
/// Nothing tells whether the hyphen belongs to the word. In front of a lowercase letter, it mostly does not, as
/// in `Kündi-gung`. In front of an uppercase letter or a digit, it mostly does, as in `System-Prompt`.
fn link_between<'a>(before: &str, division: &'a str, behind: &str) -> &'a str {
    let is_within_word = before.trim_end_matches(is_combining_mark).ends_with(char::is_alphabetic) && behind.starts_with(char::is_alphanumeric);
    let goes_on_lowercase = behind.starts_with(|character: char| character.is_alphabetic() && !character.is_uppercase());

    match division {
        _ if is_within_word && goes_on_lowercase => "",
        DIVISION_MARK if is_within_word => "-",
        DIVISION_MARK => "",
        _ => division,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn joined(text: &str) -> String {
        join_divided_words(text.to_string())
    }

    #[test]
    fn a_divided_word_is_joined() {
        for (text, expected) in [
            ("Die Kündi\u{2}gung", "Die Kündigung"),
            ("Grö\u{2}ße, Stra\u{2}ßen, mé\u{2}téo, mia\u{2}ła, iş\u{2}lem", "Größe, Straßen, météo, miała, işlem"),
            ("про\u{2}верка 한국\u{2}한국어 日\u{2}本", "проверка 한국한국어 日本"),
            ("Fu\u{308}\u{2}ße, a\u{2}a\u{308}", "Fu\u{308}ße, aa\u{308}"),
            ("Umsatz\u{2}steuer\u{2}betrag", "Umsatzsteuerbetrag"),
            ("a\u{2}b\u{2}C\u{2}d", "ab-Cd"),
        ] {
            assert_eq!(joined(text), expected, "in {text:?}");
        }
    }

    /// Behind a hyphen of its own, a word mostly goes on with an uppercase letter or a digit.
    #[test]
    fn a_word_keeps_the_hyphen_in_front_of_an_uppercase_letter_or_a_digit() {
        assert_eq!(joined("System\u{2}Prompt, Covid\u{2}19, Ost\u{2}Österreich, Нью\u{2}Йорк"), "System-Prompt, Covid-19, Ost-Österreich, Нью-Йорк");
    }

    /// PDFium leaves the hyphen and the line break where it does not recognize a divided word.
    #[test]
    fn a_word_is_joined_where_pdfium_left_its_hyphen() {
        for (text, expected) in [
            ("Fu\u{308}-\r\nße", "Fu\u{308}ße"),
            ("Ku\u{2010}\r\nchen про\u{AD}\nверка", "Kuchen проверка"),
            ("Wort- \r\n teil", "Wortteil"),
        ] {
            assert_eq!(joined(text), expected, "in {text:?}");
        }
    }

    #[test]
    fn a_line_which_ends_at_another_hyphen_stays() {
        for text in ["System\u{2010}\r\nPrompt", "Seite 10-\r\n12", "A4-\r\npapier", "Wort -\r\nnächste", "eins --\r\nzwei", "ß-\r\n\r\nzwei", "eins-\r\n- zwei", "-\r\nzwei", "Ende-\r\n", "Ende-", "gut-gemeint\u{2011}er"] {
            assert_eq!(joined(text), text);
        }
    }

    #[test]
    fn the_control_character_never_stays() {
        assert_eq!(joined("\u{2}eins \u{2} zwei\u{2} 1\u{2}2 \u{2}\u{2}drei\u{2}\u{2}vier fünf\u{2}"), "eins  zwei 12 dreivier fünf");
    }

    #[test]
    fn a_text_without_a_divided_word_stays() {
        for text in ["", "Ärger ß € é ø ş ł ж 日本 한 a\u{308}\r\nZeile-zwei – drei"] {
            assert_eq!(joined(text), text);
        }
    }
}