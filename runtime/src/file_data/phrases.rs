//! Finds phrases in the text of a file as a person reading it would, see `PhraseMatcher`.

use crate::prompt_injection::normalize::{fold_for_search, fold_for_search_into};
use aho_corasick::AhoCorasick;
use std::fmt;

/// How many phrases a search looks for at once.
pub const MAX_PHRASES: usize = 5;

/// How many characters a phrase holds at most, counted as the app counts them, in UTF-16.
pub const MAX_PHRASE_CHARACTERS: usize = 200;

/// Why a search cannot look for its phrases.
#[derive(Debug, PartialEq, Eq)]
pub enum PhraseError {
    /// The search names no phrase.
    NoPhrases,

    /// The search names more than `MAX_PHRASES` phrases.
    TooManyPhrases(usize),

    /// The phrase at this position holds more than `MAX_PHRASE_CHARACTERS` characters.
    TooLong(usize),

    /// The phrase at this position holds a line break, while a hit lies within one line.
    SeveralLines(usize),

    /// The phrase at this position holds nothing to search for, see `is_searchable`.
    NotSearchable(usize),

    /// The phrases cannot be searched for together, which only phrases far longer than allowed could cause.
    Unbuildable(String),
}

impl fmt::Display for PhraseError {
    fn fmt(&self, formatter: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            PhraseError::NoPhrases => write!(formatter, "The search names no phrase."),
            PhraseError::TooManyPhrases(count) => write!(formatter, "The search names {count} phrases, more than {MAX_PHRASES}."),
            PhraseError::TooLong(index) => write!(formatter, "Phrase {} holds more than {MAX_PHRASE_CHARACTERS} characters.", index + 1),
            PhraseError::SeveralLines(index) => write!(formatter, "Phrase {} holds a line break.", index + 1),
            PhraseError::NotSearchable(index) => write!(formatter, "Phrase {} holds only whitespace or characters a search passes over.", index + 1),
            PhraseError::Unbuildable(reason) => write!(formatter, "The phrases cannot be searched for: {reason}"),
        }
    }
}

/// Where a phrase stands in a text.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct PhraseMatch {
    /// The first byte of the match in the text.
    pub start: usize,

    /// The byte behind the match in the text.
    pub end: usize,

    /// The phrase which matched, by its position among the phrases of the search.
    pub phrase_index: usize,
}

/// Whether a phrase holds anything to search for. A phrase of whitespace, or of characters a
/// search passes over, such as a soft hyphen, would match everywhere without matching anything.
pub fn is_searchable(phrase: &str) -> bool {
    let mut folded = String::new();
    fold_for_search_into(phrase, &mut folded);
    !folded.is_empty()
}

/// Finds phrases in the texts of a file: regardless of case, of how a character is composed, and
/// of the whitespace between two words, but never by taking one letter for another.
///
/// So `Kündigung` finds `KÜNDIGUNG`, an `ä` written as one character finds one written as an `a`
/// with two dots (NFC and NFD, as files from macOS hold them), a soft hyphen or a zero-width
/// space inside a word does not hide it, and a phrase finds its words across a line break inside
/// a page. An `ä` never finds an `a`, and an `ł` never an `l`. Unlike the comparison of the app,
/// a ligature such as `ﬁ` and a full-width letter stay apart from the letters they look like, and
/// whether `ß` finds `ss` is no promise.
///
/// Both the phrases and each text are compared in the view of `fold_for_search`. Most texts hold
/// none of the phrases, so the view of a text is written without its way back to the text, see
/// `fold_for_search_into`, and only a text which holds a phrase is written once more with it.
pub struct PhraseMatcher {
    automaton: AhoCorasick,

    /// The view of the text searched last, kept to write the next one without allocating.
    folded: String,
}

impl PhraseMatcher {
    /// Prepares the search for the phrases, each of a single line and searchable.
    pub fn new(phrases: &[String]) -> Result<Self, PhraseError> {
        if phrases.is_empty() {
            return Err(PhraseError::NoPhrases);
        }

        if phrases.len() > MAX_PHRASES {
            return Err(PhraseError::TooManyPhrases(phrases.len()));
        }

        let mut folded_phrases = Vec::with_capacity(phrases.len());
        for (index, phrase) in phrases.iter().enumerate() {
            if phrase.encode_utf16().count() > MAX_PHRASE_CHARACTERS {
                return Err(PhraseError::TooLong(index));
            }

            if phrase.contains(['\n', '\r', '\u{0B}', '\u{0C}', '\u{85}', '\u{2028}', '\u{2029}']) {
                return Err(PhraseError::SeveralLines(index));
            }

            let mut folded = String::new();
            fold_for_search_into(phrase, &mut folded);
            if folded.is_empty() {
                return Err(PhraseError::NotSearchable(index));
            }

            folded_phrases.push(folded);
        }

        let automaton = AhoCorasick::new(&folded_phrases).map_err(|error| PhraseError::Unbuildable(error.to_string()))?;
        Ok(Self { automaton, folded: String::new() })
    }

    /// Finds the phrases in a text, in the order of their start and then of their end. Matches of
    /// one phrase never overlap; those of different phrases may.
    pub fn find(&mut self, text: &str) -> Vec<PhraseMatch> {
        fold_for_search_into(text, &mut self.folded);

        // The automaton reports every match where it ends. Keeping only the matches of a phrase
        // which start behind its previous one finds each phrase from left to right:
        let mut ends = [0usize; MAX_PHRASES];
        let mut found = Vec::new();
        for found_match in self.automaton.find_overlapping_iter(self.folded.as_str()) {
            let phrase_index = found_match.pattern().as_usize();
            if found_match.start() < ends[phrase_index] {
                continue;
            }

            ends[phrase_index] = found_match.end();
            found.push(PhraseMatch { start: found_match.start(), end: found_match.end(), phrase_index });
        }

        if found.is_empty() {
            return found;
        }

        let mapped = fold_for_search(text);
        debug_assert_eq!(mapped.text, self.folded, "both views of a search have to be the same");
        for phrase_match in &mut found {
            (phrase_match.start, phrase_match.end) = mapped.to_source_range(phrase_match.start, phrase_match.end);
        }

        found.sort_by_key(|phrase_match| (phrase_match.start, phrase_match.end));
        found
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn matcher(phrases: &[&str]) -> PhraseMatcher {
        let phrases: Vec<String> = phrases.iter().map(|phrase| phrase.to_string()).collect();
        PhraseMatcher::new(&phrases).expect("the phrases must be searchable")
    }

    /// The parts of the text which the phrases matched, as the text holds them.
    fn found<'a>(text: &'a str, phrases: &[&str]) -> Vec<&'a str> {
        matcher(phrases).find(text).iter().map(|phrase_match| &text[phrase_match.start..phrase_match.end]).collect()
    }

    #[test]
    fn case_does_not_matter_in_any_script() {
        let cases = [
            ("Die KÜNDIGUNG erfolgt", "kündigung", "KÜNDIGUNG"),
            ("ЖУРНАЛ und журнал", "Журнал", "ЖУРНАЛ"),
            ("Café ÉTÉ", "été", "ÉTÉ"),
            ("東京は日本の首都", "日本", "日本"),
            ("저는 한국어를 배워요", "한국어", "한국어"),
            ("Sie wohnt in Łódź, nicht in Lodz", "łódź", "Łódź"),
        ];

        for (text, phrase, expected) in cases {
            assert_eq!(found(text, &[phrase]).first().copied(), Some(expected), "{phrase} in {text}");
        }
    }

    #[test]
    fn every_character_of_the_usual_scripts_finds_its_capital() {
        const TEXT: &str = "Ä ẞ € É Ø Ş Ł Ж 日本 한";
        let phrases = ["ä", "ß", "€", "é", "ø", "ş", "ł", "ж", "日本", "한"];
        let expected = ["Ä", "ẞ", "€", "É", "Ø", "Ş", "Ł", "Ж", "日本", "한"];

        for (phrase, expected) in phrases.into_iter().zip(expected) {
            assert_eq!(found(TEXT, &[phrase]), vec![expected], "{phrase}");
        }
    }

    #[test]
    fn a_composed_letter_finds_a_decomposed_one_and_the_other_way_around() {
        const DECOMPOSED: &str = "Ku\u{0308}ndigung";

        assert_eq!(found(&format!("Die {DECOMPOSED} erfolgt"), &["Kündigung"]), vec![DECOMPOSED], "The match covers the decomposed letter whole, as the file holds it.");
        assert_eq!(found("Die Kündigung erfolgt", &[DECOMPOSED]), vec!["Kündigung"]);
    }

    #[test]
    fn a_letter_is_never_taken_for_another() {
        let cases = [
            ("Die Kundigung erfolgt", "Kündigung"),
            ("Die Kündigung erfolgt", "Kundigung"),
            ("Wir wohnen in Lodz", "Łódź"),
            ("Søren", "Soren"),
            ("Şehir", "Sehir"),
        ];

        for (text, phrase) in cases {
            assert!(found(text, &[phrase]).is_empty(), "{phrase} in {text}");
        }
    }

    #[test]
    fn any_run_of_whitespace_matches_any_other() {
        const TEXT: &str = "Die\n  Kündigung\r\n\terfolgt schriftlich";

        assert_eq!(found(TEXT, &["  die kündigung   erfolgt "]), vec!["Die\n  Kündigung\r\n\terfolgt"], "The match ends at the last letter of the phrase, as the file holds it.");
        assert_eq!(found("Die\u{00A0}Kündigung\u{3000}erfolgt", &["die kündigung erfolgt"]).len(), 1, "A no-break space and an ideographic space are whitespace as well.");
    }

    #[test]
    fn a_character_a_reader_cannot_see_does_not_hide_a_word() {
        assert_eq!(found("Die Kün\u{00AD}digung erfolgt", &["Kündigung"]), vec!["Kün\u{00AD}digung"], "Word files and web pages hide soft hyphens inside words, where a line may break.");
        assert_eq!(found("Die Kün\u{200B}digung erfolgt", &["Kündigung"]), vec!["Kün\u{200B}digung"]);
        assert_eq!(found("Die Kündigung erfolgt", &["Kün\u{2060}digung"]), vec!["Kündigung"]);
    }

    #[test]
    fn the_matches_of_several_phrases_come_in_the_order_of_the_text() {
        const TEXT: &str = "Laufzeit, dann Kündigung, dann Laufzeitende, laufzeitlaufzeit";

        let matches = matcher(&["Kündigung", "Laufzeit"]).find(TEXT);

        let shown: Vec<(&str, usize)> = matches.iter().map(|phrase_match| (&TEXT[phrase_match.start..phrase_match.end], phrase_match.phrase_index)).collect();
        assert_eq!(shown, vec![("Laufzeit", 1), ("Kündigung", 0), ("Laufzeit", 1), ("laufzeit", 1), ("laufzeit", 1)], "Matches of one phrase follow each other without overlapping.");
    }

    #[test]
    fn the_matches_of_different_phrases_may_overlap_while_those_of_one_phrase_do_not() {
        assert_eq!(found("aaaa", &["aa"]), vec!["aa", "aa"]);
        assert_eq!(found("Vertragslaufzeit", &["Vertrags", "slauf"]), vec!["Vertrags", "slauf"]);
        assert_eq!(found("Mietvertrag", &["vertrag", "Vertrag"]), vec!["vertrag", "vertrag"], "Two phrases which fold alike both find the text.");
    }

    #[test]
    fn a_phrase_finds_characters_beyond_the_basic_plane() {
        assert_eq!(found("Ein 😀 Gesicht", &["😀 GESICHT"]), vec!["😀 Gesicht"]);
    }

    #[test]
    fn a_phrase_of_ignored_characters_is_no_phrase() {
        assert!(is_searchable("Kündigung"));
        assert!(is_searchable("日本"));

        for phrase in ["\u{00AD}", "\u{200B}\u{00AD}", "\u{E0049}\u{E0067}", "", "  \t "] {
            assert!(!is_searchable(phrase), "{phrase:?}");
            assert_eq!(PhraseMatcher::new(&[phrase.to_string()]).err(), Some(PhraseError::NotSearchable(0)), "{phrase:?}");
        }
    }

    #[test]
    fn the_phrases_of_a_search_are_checked_strictly() {
        let phrases = |list: &[&str]| -> Vec<String> { list.iter().map(|phrase| phrase.to_string()).collect() };

        assert_eq!(PhraseMatcher::new(&[]).err(), Some(PhraseError::NoPhrases));
        assert_eq!(PhraseMatcher::new(&phrases(&["a", "b", "c", "d", "e", "f"])).err(), Some(PhraseError::TooManyPhrases(6)));
        assert_eq!(PhraseMatcher::new(&phrases(&["Kündigung", "erste\nzweite"])).err(), Some(PhraseError::SeveralLines(1)));
        assert_eq!(PhraseMatcher::new(&phrases(&["erste\u{2028}zweite"])).err(), Some(PhraseError::SeveralLines(0)));

        // 100 emoji take 200 characters in UTF-16, as the app counts them; one more is too many:
        assert!(PhraseMatcher::new(&["😀".repeat(100)]).is_ok());
        assert_eq!(PhraseMatcher::new(&["😀".repeat(101)]).err(), Some(PhraseError::TooLong(0)));
        assert!(PhraseMatcher::new(&["日".repeat(200)]).is_ok());
    }

    #[test]
    fn both_views_of_a_search_are_the_same() {
        let texts = [
            "",
            "   ",
            "Plain ASCII,\twith\r\n  whitespace\u{0B}and\u{0C}more  ",
            "  Die\u{00A0}KÜNDIGUNG\u{3000}erfolgt\u{0085}schriftlich ",
            "Ku\u{0308}ndigung, Kün\u{00AD}digung, Kün\u{200B}digung",
            "Ä ẞ € É Ø Ş Ł Ж 日本 한 😀 İstanbul",
            "\u{200B}\u{FEFF} start with invisible characters",
        ];

        let mut folded = String::from("left over from the text before");
        for text in texts {
            fold_for_search_into(text, &mut folded);
            assert_eq!(fold_for_search(text).text, folded, "{text:?}");
        }
    }
}