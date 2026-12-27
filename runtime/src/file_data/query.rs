//! The query of `GET /retrieval/fs/extract`.

use std::fmt;
use std::num::NonZeroUsize;
use serde::{Deserialize, Deserializer};
use serde::de::{Error as SerdeError, Visitor};

#[derive(Deserialize)]
#[cfg_attr(test, derive(Default))]
pub struct ExtractDataQuery {
    pub(super) path: String,
    pub(super) stream_id: String,
    #[serde(deserialize_with = "deserialize_bool_case_insensitive")]
    pub(super) extract_images: bool,
    #[serde(default, deserialize_with = "deserialize_bool_case_insensitive")]
    pub(super) include_token_count: bool,
    #[serde(default)]
    pub(super) tokenizer_path: String,

    /// How many characters of the content the app takes at most, see `CharacterBudget`. Without a
    /// limit, the whole file is read.
    #[serde(default)]
    pub(super) max_characters: Option<NonZeroUsize>,

    /// The first unit of the part to read, counted from 1, see `ReadUnit`. Without it, the part
    /// starts at the beginning of the file.
    #[serde(default)]
    pub(super) from: Option<NonZeroUsize>,

    /// The last unit of the part to read. Without it, the part goes to the end of the file.
    #[serde(default)]
    pub(super) to: Option<NonZeroUsize>,

    /// The sheet of a workbook to read, by the name `Metadata::Facts` gives it, i.e., as the
    /// prompt-injection filter left it. Without it, every sheet is read, from the first on.
    #[serde(default)]
    pub(super) sheet: Option<String>,

    /// How many characters at the start of the part the app received already, counted in UTF-16
    /// code units as .NET counts, of the content as the prompt-injection filter released it. The app
    /// passes what it received of the unit where the last part stopped, see `Metadata::PartEnd`.
    #[serde(default)]
    pub(super) skip_characters: usize,

    /// Whether the first line of the file comes along when the part starts later. The first line of
    /// a CSV file usually names the columns. Only a line or a row of a sheet comes along so: a page or
    /// a slide heads nothing which follows it, and a reader which reads ahead of a part for the
    /// prompt-injection filter would otherwise send that unit.
    #[serde(default, deserialize_with = "deserialize_bool_case_insensitive")]
    pub(super) with_first_line: bool,

    /// Whether the app wants the facts about the file and the end of the part, see `Metadata::Facts`
    /// and `Metadata::PartEnd`.
    #[serde(default, deserialize_with = "deserialize_bool_case_insensitive")]
    pub(super) with_facts: bool,

    /// Whether the app wants the formulas of a workbook as well, see `Metadata::Formulas`. The rows
    /// hold their results either way. Only a part with its facts can have them, since the app then takes
    /// no more characters than it asks for, and the formulas count as well.
    #[serde(default, deserialize_with = "deserialize_bool_case_insensitive")]
    pub(super) with_formulas: bool,
}

fn deserialize_bool_case_insensitive<'de, D>(deserializer: D) -> std::result::Result<bool, D::Error>
where
    D: Deserializer<'de>,
{
    struct BoolVisitor;

    impl<'de> Visitor<'de> for BoolVisitor {
        type Value = bool;

        fn expecting(&self, formatter: &mut fmt::Formatter) -> fmt::Result {
            formatter.write_str("a boolean value")
        }

        fn visit_bool<E>(self, value: bool) -> std::result::Result<Self::Value, E> {
            Ok(value)
        }

        fn visit_str<E>(self, value: &str) -> std::result::Result<Self::Value, E>
        where
            E: SerdeError,
        {
            match value.to_ascii_lowercase().as_str() {
                "true" | "1" => Ok(true),
                "false" | "0" => Ok(false),
                _ => Err(E::invalid_value(serde::de::Unexpected::Str(value), &self)),
            }
        }
    }

    deserializer.deserialize_any(BoolVisitor)
}

#[cfg(test)]
mod tests {
    use super::*;
    use axum::extract::Query;

    /// The app sends the limit as a query parameter, and only when it has one.
    #[test]
    fn the_character_limit_arrives_as_the_app_sends_it() {
        let limit_of = |uri: &str| {
            let uri: axum::http::Uri = uri.parse().expect("the address must be valid");
            Query::<ExtractDataQuery>::try_from_uri(&uri).expect("the query must be valid").0.max_characters
        };

        assert_eq!(limit_of("/retrieval/fs/extract?path=a.txt&stream_id=1&extract_images=False&include_token_count=false&max_characters=400000"), NonZeroUsize::new(400_000));
        assert_eq!(limit_of("/retrieval/fs/extract?path=a.txt&stream_id=1&extract_images=False&include_token_count=false"), None);
    }
}