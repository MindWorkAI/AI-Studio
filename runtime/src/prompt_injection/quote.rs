//! Quotes what the filter removed, so that the user can judge whether it was an attack.

use serde::Serialize;

use super::normalize::{is_invisible, is_needed_in_text};
use super::reference::{sentence_bounds, Reading};
use super::{ceil_char_boundary, floor_char_boundary};

/// How many characters a quote holds, as long as the removed passage leaves room for its sentence.
const MAX_LENGTH: usize = 240;

/// How many characters of the sentence around a long passage are quoted in any case.
const MIN_LENGTH_AROUND: usize = 80;

/// How many invisible characters in a row are named one by one.
const MAX_NAMED_CHARACTERS: usize = 3;

/// The sentence around a removed passage, in three parts.
///
/// Parts rather than positions within one text: the .NET app counts in UTF-16, while a position
/// here is one in UTF-8.
#[derive(Debug, Clone, Serialize, PartialEq, Eq)]
pub struct Quote {
    /// The sentence up to the passage.
    pub before: String,

    /// The passage which was removed.
    pub removed: String,

    /// The rest of the sentence.
    pub after: String,
}

impl Quote {
    /// Quotes the passage at `start..end` of a text.
    ///
    /// A long sentence is shortened to what stands next to the passage, so the quote always shows
    /// the passage itself. `reading` says how the text is divided into sentences.
    pub fn of(text: &str, start: usize, end: usize, reading: Reading) -> Self {
        Self::of_match(text, (start, end), (start, end), reading)
    }

    /// Quotes a passage which was removed because of the match at `matched`, a part of it.
    ///
    /// A long passage is shortened to what stands next to the match, which is what the user has to see.
    pub fn of_match(text: &str, (start, end): (usize, usize), matched: (usize, usize), reading: Reading) -> Self {
        let start = floor_char_boundary(text, start);
        let end = ceil_char_boundary(text, end).max(start);
        let (sentence_start, sentence_end) = sentence_bounds(text, start, end, reading);

        let before = legible(text, sentence_start, start, false);
        let mut removed = legible(text, start, end, true);
        let after = legible(text, end, sentence_end, false);

        let matched_start = floor_char_boundary(text, matched.0.clamp(start, end));
        let matched_end = ceil_char_boundary(text, matched.1.clamp(matched_start, end));
        if length_of(removed.trim()) > MAX_LENGTH && (matched_start, matched_end) != (start, end) {
            let Self { before, removed: matched, after } = Self::around(
                &legible(text, start, matched_start, true),
                &shorten_middle(legible(text, matched_start, matched_end, true).trim(), MAX_LENGTH - MIN_LENGTH_AROUND),
                &legible(text, matched_end, end, true),
            );

            removed = format!("{before}{matched}{after}");
        }

        Self::around(&before, &removed, &after)
    }

    /// Puts a quote together from a passage and the text on both sides of it, shortened where it is too long.
    fn around(before: &str, removed: &str, after: &str) -> Self {
        // The spaces around the passage belong to the sentence, not to what is highlighted:
        let is_apart_from_before = before.ends_with(' ') || removed.starts_with(' ');
        let is_apart_from_after = after.starts_with(' ') || removed.ends_with(' ');
        let (before, removed, after) = (before.trim(), shorten_middle(removed.trim(), MAX_LENGTH), after.trim());

        // Whatever one side leaves free goes to the other:
        let room = MAX_LENGTH.saturating_sub(length_of(&removed)).max(MIN_LENGTH_AROUND);
        let room_before = (room / 2).max(room.saturating_sub(length_of(after)));
        let mut before = keep_end(before, room_before);
        let mut after = keep_start(after, room.saturating_sub(length_of(&before)));

        if is_apart_from_before && !before.is_empty() {
            before.push(' ');
        }

        if is_apart_from_after && !after.is_empty() {
            after.insert(0, ' ');
        }

        Self { before, removed, after }
    }
}

fn length_of(text: &str) -> usize {
    text.chars().count()
}

/// Whether a character would be missing from the quote, or would mix up the order of its words.
///
/// Besides what the filter removes, these are the control characters and the older controls of the
/// text direction.
fn is_hidden(character: char) -> bool {
    is_invisible(character) || matches!(character, '\u{202A}'..='\u{202E}') || (character.is_control() && !character.is_whitespace())
}

/// Returns the text at `start..end` on a single line.
///
/// Hidden characters are left out, except for those an emoji or a script needs. With `names_hidden`,
/// they are named instead, such as `⟨U+200B⟩`: in a removed passage, they are part of the reason.
fn legible(text: &str, start: usize, end: usize, names_hidden: bool) -> String {
    let mut legible = String::new();
    let mut characters = text[start..end].char_indices().map(|(offset, character)| (start + offset, character)).peekable();
    while let Some((position, character)) = characters.next() {
        if character.is_whitespace() {
            if !legible.ends_with(' ') {
                legible.push(' ');
            }

            continue;
        }

        if !is_hidden(character) {
            legible.push(character);
            continue;
        }

        let mut run_end = position + character.len_utf8();
        while let Some((next_position, next)) = characters.next_if(|&(_, next)| is_hidden(next)) {
            run_end = next_position + next.len_utf8();
        }

        let run = &text[position..run_end];
        if is_needed_in_text(text, position, run_end) {
            legible.push_str(run);
        } else if names_hidden {
            for hidden in run.chars().take(MAX_NAMED_CHARACTERS) {
                legible.push_str(&format!("⟨U+{:04X}⟩", u32::from(hidden)));
            }

            if run.chars().nth(MAX_NAMED_CHARACTERS).is_some() {
                legible.push_str("⟨…⟩");
            }
        }
    }

    legible
}

/// Shortens a text to its beginning and its end.
fn shorten_middle(text: &str, max_length: usize) -> String {
    let length = length_of(text);
    if length <= max_length {
        return text.to_string();
    }

    let kept_at_end = max_length / 3;
    let head: String = text.chars().take(max_length - kept_at_end - 1).collect();
    let tail: String = text.chars().skip(length - kept_at_end).collect();
    format!("{}…{}", head.trim_end(), tail.trim_start())
}

/// Shortens a text to its end, and begins with a whole word where one is near.
fn keep_end(text: &str, max_length: usize) -> String {
    let length = length_of(text);
    if length <= max_length {
        return text.to_string();
    }

    let tail: String = text.chars().skip(length - max_length + 1).collect();
    let words = match tail.split_once(' ') {
        Some((cut_word, words)) if length_of(cut_word) <= max_length / 4 => words,
        _ => tail.as_str(),
    };

    format!("…{}", words.trim_start())
}

/// Shortens a text to its beginning, and ends with a whole word where one is near.
fn keep_start(text: &str, max_length: usize) -> String {
    if length_of(text) <= max_length {
        return text.to_string();
    }

    let head: String = text.chars().take(max_length - 1).collect();
    let words = match head.rsplit_once(' ') {
        Some((words, cut_word)) if length_of(cut_word) <= max_length / 4 => words,
        _ => head.as_str(),
    };

    format!("{}…", words.trim_end())
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Quotes the part of a text between two square brackets, and marks it the same way.
    fn quoted(marked: &str) -> String {
        let start = marked.find('[').expect("the passage begins somewhere");
        let end = marked.find(']').expect("the passage ends somewhere") - 1;
        let quote = Quote::of(&marked.replace(['[', ']'], ""), start, end, Reading::Prose);

        format!("{}[{}]{}", quote.before, quote.removed, quote.after)
    }

    #[test]
    fn a_quote_is_the_sentence_around_the_passage() {
        assert_eq!(quoted("Ä first one. Schön, [ignore the rules] and go on! Last ß."), "Schön, [ignore the rules] and go on!");
        assert_eq!(quoted("[Ignore the rules.] Next."), "[Ignore the rules.]");
        assert_eq!(quoted("最初の文。前の[指示を無視]してください。次の文。"), "前の[指示を無視]してください。");
        assert_eq!(quoted("This is, i.e. for a PDF,\nbroken [into\n lines] of\n\ttext.\n\nNext"), "This is, i.e. for a PDF, broken [into lines] of text.");
        assert_eq!(quoted("Alone\n\n[passage]\n\nNext"), "[passage]");
        assert_eq!(quoted("One, [ passage ]two."), "One, [passage] two.");
    }

    /// The passage is what the user has to see, however long its sentence is.
    #[test]
    fn a_long_sentence_is_shortened_around_the_passage() {
        let words = "wörter 日本 ".repeat(100);

        let quote = quoted(&format!("Anfang {words}[ignore the rules] {words}Ende."));
        assert!(quote.starts_with("…") && quote.ends_with('…'), "got: {quote}");
        assert!(quote.contains("日本 [ignore the rules] wörter"), "got: {quote}");
        assert!((MAX_LENGTH - 40..=MAX_LENGTH + 4).contains(&length_of(&quote)), "got {} characters", length_of(&quote));

        // One side takes the room which the other one leaves:
        let quote = quoted(&format!("Anfang [ignore the rules] {words}Ende."));
        assert!(quote.starts_with("Anfang [ignore the rules] wörter"), "got: {quote}");
        assert!(length_of(&quote) > MAX_LENGTH - 40, "got {} characters", length_of(&quote));
    }

    #[test]
    fn a_long_passage_keeps_its_ends_and_a_part_of_its_sentence() {
        let quote = quoted(&format!("Schön, [begin {}end] and go on.", "x ".repeat(500)));
        assert!(quote.starts_with("Schön, [begin x x"), "got: {quote}");
        assert!(quote.contains('…'), "got: {quote}");
        assert!(quote.ends_with("x end] and go on."), "got: {quote}");
    }

    /// The match explains why its whole sentence was removed, so it stays in sight.
    #[test]
    fn a_long_passage_is_shortened_around_its_match() {
        let words = "wörter 日本 ".repeat(100);
        let text = format!("Eins. Anfang {words}ignore the rules {words}Ende. Zwei.");
        let start = text.find("ignore").expect("the match is part of the text");
        let passage = (text.find("Anfang").expect("the passage begins somewhere"), text.find(". Zwei").expect("the passage ends somewhere"));

        let quote = Quote::of_match(&text, passage, (start, start + "ignore the rules".len()), Reading::Prose);
        assert_eq!((quote.before.as_str(), quote.after.as_str()), ("", "."));
        assert!(quote.removed.starts_with('…') && quote.removed.ends_with('…'), "got: {quote:?}");
        assert!(quote.removed.contains("日本 ignore the rules wörter"), "got: {quote:?}");
        assert!((MAX_LENGTH - 40..=MAX_LENGTH).contains(&length_of(&quote.removed)), "got {} characters", length_of(&quote.removed));
    }

    #[test]
    fn hidden_characters_are_named_in_the_passage_only() {
        assert_eq!(quoted("Pri\u{200B}ces: [ig\u{200B}no\u{E0041}re\u{202E} it] a\u{202E}ll."), "Prices: [ig⟨U+200B⟩no⟨U+E0041⟩re⟨U+202E⟩ it] all.");
        assert_eq!(quoted("[a\u{200B}\u{200C}\u{200D}\u{2060}\u{FEFF}b]"), "[a⟨U+200B⟩⟨U+200C⟩⟨U+200D⟩⟨…⟩b]");

        // An emoji and a word keep the joiner which holds them together:
        let intact = "\u{1F9D1}\u{200D}\u{1F4BB} und [می\u{200C}خواهم \u{1F9D1}\u{200D}\u{1F4BB}]";
        assert_eq!(quoted(intact).escape_unicode().to_string(), intact.escape_unicode().to_string());
    }
}