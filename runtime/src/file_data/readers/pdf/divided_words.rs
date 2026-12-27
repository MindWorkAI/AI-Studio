//! Joining the words which the end of a line divides, see `join_divided_words`.

use regex::Regex;
use std::collections::HashSet;
use std::sync::LazyLock;
use unicode_normalization::char::is_combining_mark;

/// The control character which PDFium writes for a hyphen and the line break behind it.
const DIVISION_MARK: &str = "\u{2}";

/// How many characters of a longer word count when we look for it on its page. Without a limit, a word of many
/// parts would be read from its start again for each of them.
const MAX_COMPARED_CHARACTERS: usize = 100;

/// The end of a line at a hyphen, whether PDFium took it for the end of a divided word or not.
const DIVISION_PATTERN: &str = r"\x{0002}|[-\x{2010}\x{00AD}][ \t]*\r?\n[ \t]*";

static DIVISION: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new(DIVISION_PATTERN).expect("the pattern for divisions must compile")
});

/// Matches a word with the hyphens and the divisions within it, see `is_word_character`.
static WORD: LazyLock<Regex> = LazyLock::new(|| {
    Regex::new(&format!(r"[\p{{Alphabetic}}\p{{N}}\p{{M}}]+(?:(?:[-\x{{2010}}\x{{2011}}]|{DIVISION_PATTERN})[\p{{Alphabetic}}\p{{N}}\p{{M}}]+)*"))
        .expect("the pattern for words must compile")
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

    let page_words = undivided_words_of(&text);
    let mut joined = String::with_capacity(text.len());
    let mut copied_to = 0;
    for division in DIVISION.find_iter(&text) {
        joined.push_str(&text[copied_to..division.start()]);
        copied_to = division.end();

        let link = link_between(&joined, division.as_str(), &text[copied_to..], &page_words);
        joined.push_str(link);
    }

    joined.push_str(&text[copied_to..]);
    joined
}

/// Returns what stands between the two parts of a text which the given division parts.
///
/// Nothing tells whether the hyphen belongs to the word, so the word is spelled like elsewhere on its page. When
/// it stands there in neither way or in both, a lowercase letter mostly goes on with a word without a hyphen, as
/// in `Kündi-gung`, while an uppercase letter or a digit mostly follows a hyphen, as in `System-Prompt`.
fn link_between<'a>(before: &str, division: &'a str, behind: &str, page_words: &HashSet<String>) -> &'a str {
    let is_mark = division == DIVISION_MARK;
    let is_within_word = before.trim_end_matches(is_combining_mark).ends_with(char::is_alphabetic) && behind.starts_with(char::is_alphanumeric);
    let goes_on_lowercase = behind.starts_with(|character: char| character.is_alphabetic() && !character.is_uppercase());

    // PDFium left the hyphen, which may as well be the one of a range or of a list:
    if !is_within_word || !is_mark && !goes_on_lowercase {
        return if is_mark { "" } else { division };
    }

    let (start, rest) = (end_of_word_before(before), start_of_word_behind(behind));
    let is_joined_on_page = page_words.contains(&with_plain_hyphens(&format!("{start}{rest}")));
    let is_hyphenated_on_page = page_words.contains(&with_plain_hyphens(&format!("{start}-{rest}")));
    let is_joined = if is_joined_on_page == is_hyphenated_on_page { goes_on_lowercase } else { is_joined_on_page };

    match division.chars().next() {
        _ if is_joined => "",
        Some('\u{2010}') => "\u{2010}",
        _ => "-",
    }
}

/// Returns the words of a page which no division touches, with plain hyphens.
fn undivided_words_of(text: &str) -> HashSet<String> {
    WORD.find_iter(text)
        .map(|word| word.as_str())
        .filter(|word| !DIVISION.is_match(word))
        .map(with_plain_hyphens)
        .collect()
}

/// Returns the word at the end of a text, or its last characters when it is too long to compare.
fn end_of_word_before(text: &str) -> &str {
    let start = text.char_indices()
        .rev()
        .take(MAX_COMPARED_CHARACTERS)
        .take_while(|&(_, character)| is_word_character(character) || is_hyphen(character))
        .last()
        .map_or(text.len(), |(start, _)| start);

    text[start..].trim_start_matches(is_hyphen)
}

/// Returns the word at the start of a text, up to its next division.
fn start_of_word_behind(text: &str) -> &str {
    let end = text.find(|character| !is_word_character(character) && !is_hyphen(character)).unwrap_or(text.len());
    text[..end].trim_end_matches(is_hyphen)
}

/// Whether a character belongs to a word: a letter, a digit, or a mark on one of them. Keep it in line with `WORD`.
fn is_word_character(character: char) -> bool {
    character.is_alphanumeric() || is_combining_mark(character)
}

fn is_hyphen(character: char) -> bool {
    matches!(character, '-' | '\u{2010}' | '\u{2011}')
}

fn with_plain_hyphens(word: &str) -> String {
    word.replace(is_hyphen, "-")
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::time::{Duration, Instant};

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

    #[test]
    fn a_word_is_spelled_like_elsewhere_on_its_page() {
        for (text, expected) in [
            ("Apple-software: Apple\u{2}software", "Apple-software: Apple-software"),
            ("MASCHINE: MA\u{2}SCHINE, MA\u{2}SCHINEN", "MASCHINE: MASCHINE, MA-SCHINEN"),
            ("Covid19 (Covid\u{2}19)", "Covid19 (Covid19)"),
            ("каких-либо, каких\u{2}либо", "каких-либо, каких-либо"),
            ("vis-à-vis vis-à\u{2}vis", "vis-à-vis vis-à-vis"),
            ("Fu\u{308}ß-weg, Fu\u{308}-\r\nßweg, Fu\u{308}ß-\r\nweg", "Fu\u{308}ß-weg, Fu\u{308}ßweg, Fu\u{308}ß-weg"),
            ("Apple\u{2010}software: Apple\u{2010}\r\nsoftware, Apple\u{2}software", "Apple\u{2010}software: Apple\u{2010}software, Apple-software"),
            ("Apple\u{2011}software: Apple\u{AD}\r\nsoftware", "Apple\u{2011}software: Apple-software"),
        ] {
            assert_eq!(joined(text), expected, "in {text:?}");
        }
    }

    #[test]
    fn a_page_without_a_clear_example_leaves_a_word_as_usual() {
        for (text, expected) in [
            ("Online-shop, Onlineshop: Online\u{2}shop", "Online-shop, Onlineshop: Onlineshop"),
            ("COVID19, COVID-19: COVID\u{2}19", "COVID19, COVID-19: COVID-19"),
            ("apple-software: Apple\u{2}software", "apple-software: Applesoftware"),
            ("Apple-softwares: Apple\u{2}software", "Apple-softwares: Applesoftware"),

            // The part of a divided word is no example:
            ("Apple-soft\u{2}ware, Apple\u{2}soft", "Apple-software, Applesoft"),
        ] {
            assert_eq!(joined(text), expected, "in {text:?}");
        }
    }

    /// Looking for the start of a word must not go back over all of its parts each time.
    #[test]
    fn an_endless_word_takes_no_endless_time() {
        const PARTS: usize = 100_000;

        let started = Instant::now();
        assert_eq!(joined(&"ä\u{2}".repeat(PARTS)), "ä".repeat(PARTS));
        assert!(started.elapsed() < Duration::from_secs(20), "it took {:?}", started.elapsed());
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