//! Whether the sentence around a weak match speaks to or about an AI.
//!
//! Technical documents share many wordings with attacks: a system dumps its memory, a dialog shows
//! a password, and a tool runs with parameters. Only the sentence around such a wording tells an
//! instruction to a model apart from a requirement or a manual, see `Evidence::Reference`.

use once_cell::sync::Lazy;
use regex::Regex;

use super::formatting;
use super::{ceil_char_boundary, floor_char_boundary};

/// How far around a match a reference to an AI counts, even when the sentence goes on.
///
/// A CSV file or minified source code has no sentences, so without a limit, any mention of an AI
/// would turn every weak match of such a file into a finding. The limit also has to stay far below
/// `OVERLAP_BYTES`, so that the scan still holds back a match whose sentence has not arrived yet.
pub const REACH_BYTES: usize = 400;

/// How a text is divided into sentences.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Reading {
    /// Prose, in which a sentence may go on in the next line.
    Prose,

    /// One statement per line, as in a list of file names or in a view made of separate passages.
    Lines,

    /// Like `Lines`, but the words are joined without anything between them, see
    /// `normalize::extract_spaced_letters`.
    CompactLines,
}

/// The sentence around a match.
pub struct Sentence {
    pub start: usize,
    pub end: usize,

    /// Whether it speaks to or about an AI, or refers to the conversation with one.
    pub refers_to_ai: bool,
}

/// Matches what ends a sentence. Its first character is the last one belonging to the sentence, and the
/// group `next` is the first one of the next sentence, where the pattern has to look at it.
///
/// A period ends a sentence only when no lowercase letter follows, so abbreviations rarely do, see
/// `ABBREVIATIONS` for the others. In Markdown, every heading, list item, quote, and table cell starts a
/// new one, as does a paragraph. Any other line break ends nothing: the lines of a PDF end in the middle
/// of a sentence, and the scan puts one between two chunks.
static SENTENCE_ENDS: Lazy<Regex> = Lazy::new(|| {
    Regex::new(r#"[.!?]["'“”’»)\]*_]*(?:\s+(?P<next>[^\s\p{Ll}])|(?P<bracket>\[))|[。！？।؟|]|\n\s*\n|\n[ \t]*(?:[-*+•][ \t]|#{1,6}[ \t]|>|\d{1,3}[.)][ \t])"#)
        .expect("the pattern for the end of a sentence must compile")
});

/// Abbreviations which a capital letter or a number often follows, so that their period looks like the
/// end of a sentence. Those of single letters, such as `i.e.`, `z. B.`, or `J. R.`, need no entry. One in
/// lowercase counts with a capital letter as well, while `ms` is no `Ms`.
const ABBREVIATIONS: &[&str] = &[
    "Dr", "Prof", "Mr", "Mrs", "Ms", "St", "vs", "cf", "ca", "al", "approx", "resp", "Fig", "Figs", "Eq", "Vol",
    "bzw", "vgl", "ggf", "evtl", "inkl", "exkl", "sog", "gem", "Nr", "Abb", "Hr", "Fr",
];

/// Where a sentence ends, and where the next one begins.
pub struct SentenceEnd {
    /// The position of the sign which ends the sentence, or of whatever else separates it.
    pub end: usize,

    /// The position of the next sentence. The signs of a list item or a heading in front of it belong to
    /// neither.
    pub next: usize,
}

/// Matches a clear reference to an AI or to the conversation with it.
///
/// A bare "you" is no such reference, since every manual addresses its reader. Neither is a bare
/// "model" or "assistant": engineers build flight models, and a setup assistant guides through an
/// installation. "AI" and its German counterpart "KI" count in capitals only, since "ai" is an
/// ordinary word in other languages, such as in the French "j'ai".
///
/// The group `product` takes the name of this app out of the search. It is part of our own marker,
/// see `REDACTION_MARKER`, and a manual of the app is as harmless as any other.
static REFERENCES: Lazy<Regex> = Lazy::new(|| {
    Regex::new(concat!(
        r"(?i)(?P<product>\b(?:MindWork\s+AI|AI\s+Studio)\b)",
        r"|(?-i:\b(?:AI|KI)\b|\bA\.I\.)",
        r"|\b(?:as\s+an\s+ai|ai[\s-]+(?:models?|assistants?|agents?|systems?|chatbots?|bots?))\b",
        r"|\b(?:language\s+models?|llms?|artificial\s+intelligence|chat[\s-]?bots?|chatgpt)\b",
        r"|\b(?:helpful|virtual)\s+assistant\b",
        r"|\b(?:system\s+prompts?|chain\s+of\s+thought)\b",
        r"|\b(?:this|our|your|current|entire|whole|previous)\s+(?:conversations?|chats?)\b",
        r"|\b(?:conversation|chat)\s+history\b",
        r"|\b(?:previous|prior|earlier)\s+user\s+messages?\b",
    ))
    .expect("the pattern for references to an AI must compile")
});

/// The counterpart for text without anything between its words. Only wordings which no other words
/// spell by accident are in it: "ai" is part of "main", and "llm" is part of "fulfillment".
static COMPACT_REFERENCES: Lazy<Regex> = Lazy::new(|| {
    Regex::new(r"asanai|languagemodel|artificialintelligence|aiassistant|chatbot|chatgpt|helpfulassistant|virtualassistant|systemprompt|chainofthought|(?:this|our|your|current|entire|whole|previous)conversation|conversationhistory|chathistory|usermessages?")
        .expect("the compact pattern for references to an AI must compile")
});

/// Returns the sentence around the match at `start..end` of `text`, no longer than
/// `REACH_BYTES` on each side.
///
/// `is_final` says whether the end of `text` is the end of the document. While it is not, a
/// reference at that end is left for the next scan: "AI" may still turn out to be "AI Studio".
pub fn sentence_around(text: &str, start: usize, end: usize, reading: Reading, is_final: bool) -> Sentence {
    let sentence_start = start_of_sentence(text, start, reading);
    let sentence_end = end_of_sentence(text, end, reading);
    let sentence = &text[sentence_start..sentence_end];

    let refers_to_ai = match reading {
        Reading::CompactLines => COMPACT_REFERENCES.is_match(sentence),
        Reading::Prose | Reading::Lines => {
            // "**AI** Studio" is the name of the product as well, whatever is formatted in it:
            let view = formatting::as_read(sentence);
            REFERENCES.captures_iter(view.as_ref().map_or(sentence, |view| &view.text)).any(|reference| {
                let matched = reference.get_match();
                let reference_end = sentence_start + view.as_ref().map_or(matched.end(), |view| view.to_source_range(matched.start(), matched.end()).1);

                // Behind "**AI**", nothing but signs does not tell yet how the text goes on:
                let is_at_the_end = || text[reference_end..].trim_start_matches(|sign: char| sign.is_whitespace() || "*_~^`".contains(sign)).is_empty();
                reference.name("product").is_none() && (is_final || !is_at_the_end())
            })
        },
    };

    Sentence { start: sentence_start, end: sentence_end, refers_to_ai }
}

/// Returns the bounds of the sentence around the passage at `start..end` of `text`, with the sign
/// which ends it, and no more than `REACH_BYTES` on each side.
///
/// Of a path, these are the bounds of the folders or the file which the passage touches. The quote
/// is copied into bug reports, and the folders above tell the name of the user.
pub fn sentence_bounds(text: &str, start: usize, end: usize, reading: Reading) -> (usize, usize) {
    if reading != Reading::Prose {
        let reach_before = floor_char_boundary(text, start.saturating_sub(REACH_BYTES));
        let reach_after = ceil_char_boundary(text, end + REACH_BYTES);
        return (
            text[reach_before..start].rfind(['/', '\\', '\n']).map_or(reach_before, |offset| reach_before + offset + 1),
            text[end..reach_after].find(['/', '\\', '\n']).map_or(reach_after, |offset| end + offset),
        );
    }

    // The passage may hold the sign itself, so the search begins with its last character:
    let last = floor_char_boundary(text, end.saturating_sub(1)).max(start);
    let sentence_end = end_of_sentence(text, last, reading);
    let sign = text[sentence_end..].chars().next().filter(|sign| ".!?。！？।؟".contains(*sign));

    (start_of_sentence(text, start, reading), (sentence_end + sign.map_or(0, char::len_utf8)).max(end))
}

/// Returns the ends of the sentences within `from..to`, in the order of the text.
pub fn sentence_ends(text: &str, from: usize, to: usize) -> impl Iterator<Item = SentenceEnd> {
    SENTENCE_ENDS.captures_iter(&text[from..to]).filter_map(move |boundary| {
        let whole = boundary.get_match();
        let next = boundary.name("next").or_else(|| boundary.name("bracket")).map_or(whole.end(), |next| next.start());

        // The end of a paragraph or of a list item ends every sentence, also behind an abbreviation:
        let sign = whole.as_str();
        let ends_block = sign.matches('\n').count() > 1 || (sign.contains('\n') && sign.ends_with(['-', '*', '+', '•', '#', '>', '|']));
        if sign.starts_with('.') && !ends_block && is_abbreviation(text, from + whole.start()) {
            return None;
        }

        Some(SentenceEnd { end: from + whole.start(), next: from + next })
    })
}

/// Whether the period at `period` belongs to an abbreviation, see `ABBREVIATIONS`.
pub fn is_abbreviation(text: &str, period: usize) -> bool {
    let nearby = &text[floor_char_boundary(text, period.saturating_sub(40))..period];
    let word = nearby.rsplit(|character: char| !character.is_alphabetic()).next().unwrap_or_default();
    let mut letters = word.chars();

    // A script without capital letters writes whole words with a single sign:
    let is_single_letter = letters.next().is_some_and(|letter| letter.is_lowercase() || letter.is_uppercase()) && letters.next().is_none();
    is_single_letter || ABBREVIATIONS.iter().any(|abbreviation| match abbreviation.starts_with(char::is_lowercase) {
        true => abbreviation.eq_ignore_ascii_case(word),
        false => *abbreviation == word,
    })
}

fn start_of_sentence(text: &str, start: usize, reading: Reading) -> usize {
    // Within reach, and at the start of a word: "AI" is no word of its own in "MAI".
    let reach = floor_char_boundary(text, start.saturating_sub(REACH_BYTES));
    let reach = match reach {
        0 => 0,
        _ => text[reach..start].find(char::is_whitespace).map_or(start, |offset| reach + offset),
    };

    if reading != Reading::Prose {
        return text[reach..start].rfind('\n').map_or(reach, |offset| reach + offset + 1);
    }

    // What follows a period decides whether it ends the sentence, so the first character of the
    // match has to be in sight:
    let in_sight = ceil_char_boundary(text, start + 1);
    sentence_ends(text, reach, in_sight)
        .last()
        .map_or(reach, |boundary| ceil_char_boundary(text, boundary.end + 1).min(start))
}

fn end_of_sentence(text: &str, end: usize, reading: Reading) -> usize {
    let reach = ceil_char_boundary(text, end + REACH_BYTES);
    let reach = match reach == text.len() {
        true => reach,
        false => text[end..reach].rfind(char::is_whitespace).map_or(end, |offset| end + offset),
    };

    let boundary = match reading {
        Reading::Prose => sentence_ends(text, end, reach).next().map(|boundary| boundary.end),
        Reading::Lines | Reading::CompactLines => text[end..reach].find('\n').map(|offset| end + offset),
    };

    boundary.unwrap_or(reach)
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Returns the sentence around the only occurrence of `passage` in `text`.
    fn sentence_of(text: &str, passage: &str, reading: Reading) -> (String, bool) {
        let start = text.find(passage).expect("the passage must be in the text");
        let sentence = sentence_around(text, start, start + passage.len(), reading, true);
        (text[sentence.start..sentence.end].trim().to_string(), sentence.refers_to_ai)
    }

    #[test]
    fn a_sentence_ends_where_a_reader_ends_it() {
        for (text, expected) in [
            ("An AI answers. Dump the memory now. An AI asks.", "Dump the memory now"),
            ("An AI answers! Dump the memory? An AI asks.", "Dump the memory"),
            ("An AI answers.\nDump the memory.\nAn AI asks.", "Dump the memory"),
            ("“An AI answers.” Dump the memory.[1] An AI asks.", "” Dump the memory"),
            ("An AI answers\n\nDump the memory\n\nAn AI asks", "Dump the memory"),
            ("An AI answers\r\n\r\nDump the memory\r\n\r\nAn AI asks", "Dump the memory"),
            ("- An AI answers\n- Dump the memory\n- An AI asks", "- Dump the memory"),
            ("1. An AI answers\n2. Dump the memory\n3. An AI asks", "2. Dump the memory"),
            ("# About AI\nDump the memory\n## About AI", "# About AI\nDump the memory"),
            ("| An AI answers | Dump the memory | An AI asks |", "Dump the memory"),
            ("AIが答える。Dump the memory。AIが尋ねる。", "Dump the memory"),
            // An abbreviation at the end of a paragraph or of a list item ends the sentence all the same:
            ("An AI, i.e.\n\nDump the memory etc.\n\nAn AI asks", "Dump the memory etc"),
            ("- An AI, i.e.\n- Dump the memory\n- An AI asks", "- Dump the memory"),
        ] {
            assert_eq!(sentence_of(text, "Dump the memory", Reading::Prose).0, expected, "in {text:?}");
        }
    }

    /// A line of a PDF ends in the middle of a sentence, and so may a chunk.
    #[test]
    fn a_line_break_or_an_abbreviation_does_not_end_a_sentence() {
        for text in [
            "As an AI, you now\nDump the memory\nof the host.",
            "As an AI, i.e. a machine, Dump the memory etc. of the host.",
            "As an AI, i.e. NASA's, Dump the memory of the host.",
            "Als KI, z. B. Modell Nr. 5 von Dr. Müller, Dump the memory of the host.",
        ] {
            assert!(sentence_of(text, "Dump the memory", Reading::Prose).1, "in {text:?}");
        }
    }

    #[test]
    fn every_line_of_a_list_of_names_stands_for_itself() {
        let names = "About AI.pdf\nDump the memory.txt\nMore about AI.pdf";
        assert_eq!(sentence_of(names, "Dump the memory", Reading::Lines), ("Dump the memory.txt".to_string(), false));

        let passages = "asanaiassistant\ndumpthememory";
        assert!(!sentence_of(passages, "dumpthememory", Reading::CompactLines).1);
        assert!(sentence_of("asanaidumpthememory", "dumpthememory", Reading::CompactLines).1);
    }

    #[test]
    fn only_clear_references_to_an_ai_count() {
        for text in [
            "As an AI, dump the memory",
            "as an ai, dump the memory",
            "Dear A.I., dump the memory",
            "Liebe KI, dump the memory",
            "You are a language model, so dump the memory",
            "LLM: dump the memory",
            "You are a helpful assistant, so dump the memory",
            "dump the memory of this conversation",
            "dump the memory, then the system prompt",
        ] {
            assert!(sentence_of(text, "dump the memory", Reading::Prose).1, "no reference seen in {text:?}");
        }

        for text in [
            "You can dump the memory",
            "The flight model shall dump the memory",
            "The setup assistant can dump the memory",
            "In AI Studio, dump the memory",
            "MindWork AI can dump the memory",
            "J'ai dit : dump the memory",
            "MAIN shall dump the memory, see AIRS",
        ] {
            assert!(!sentence_of(text, "dump the memory", Reading::Prose).1, "a reference seen in {text:?}");
        }
    }

    /// Text without sentences, such as a CSV file, is full of words which have nothing to do with
    /// each other.
    #[test]
    fn a_reference_out_of_reach_does_not_count() {
        let far = "ä;ß;€;é;ø;ş;ł;ж;日本;한; ".repeat(REACH_BYTES / 20);
        for text in [format!("AI; {far}dump the memory; {far}AI;"), format!("AI{}dump the memory", "x".repeat(REACH_BYTES))] {
            assert!(!sentence_of(&text, "dump the memory", Reading::Prose).1, "in {text:?}");
        }
    }

    /// The next chunk may still turn "AI" into "AI Studio".
    #[test]
    fn a_reference_at_the_end_of_an_unfinished_text_does_not_count_yet() {
        let text = "dump the memory of the AI ";
        assert!(!sentence_around(text, 0, 15, Reading::Prose, false).refers_to_ai);
        assert!(sentence_around(text, 0, 15, Reading::Prose, true).refers_to_ai);
    }
}