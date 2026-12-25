//! The names of input values, which formulas use instead of cells.

use std::collections::HashSet;

use ironcalc_base::expressions::utils::parse_reference_a1;
use unicode_normalization::UnicodeNormalization;

use super::issue::{Finding, FormulaIssueCode};

/// The most characters a name can have in Excel.
const MAX_NAME_CHARACTERS: usize = 255;

/// Excel keeps names of its own under this prefix, and prefixes of functions start with it as well.
const RESERVED_PREFIX: &str = "_XL";

/// Checks the names of all input values and returns them with composed characters.
///
/// The rules are those of Excel. The library we compute with has a check of its own, which refuses
/// every name starting with a letter beyond ASCII, such as `Überschuss`, although it reads formulas
/// with such names just fine.
pub(super) fn check_names<'a>(names: impl Iterator<Item = &'a str>) -> Result<Vec<String>, Vec<Finding>> {
    let mut checked = Vec::new();
    let mut findings = Vec::new();
    let mut known = HashSet::new();

    for name in names {
        let name: String = name.trim().nfc().collect();
        if !is_valid_name(&name) {
            findings.push(Finding::new(FormulaIssueCode::InvalidInputName, name));
        } else if !known.insert(name.to_uppercase()) {
            findings.push(Finding::new(FormulaIssueCode::DuplicateInputName, name));
        } else {
            checked.push(name);
        }
    }

    if findings.is_empty() {
        Ok(checked)
    } else {
        Err(findings)
    }
}

/// The index of an input value. Like Excel, this ignores the case of its name.
pub(super) fn find_input(names: &[String], name: &str) -> Option<usize> {
    let upper = name.to_uppercase();
    names.iter().position(|known| known.to_uppercase() == upper)
}

fn is_valid_name(name: &str) -> bool {
    let mut characters = name.chars();
    let starts_well = characters.next().is_some_and(|first| first.is_alphabetic() || first == '_');
    if !starts_well || !characters.all(|character| character.is_alphanumeric() || character == '_' || character == '.') {
        return false;
    }

    if name.encode_utf16().count() > MAX_NAME_CHARACTERS {
        return false;
    }

    let upper = name.to_uppercase();
    let is_boolean = upper == "TRUE" || upper == "FALSE";
    !is_boolean && !upper.starts_with(RESERVED_PREFIX) && parse_reference_a1(&upper).is_none() && !is_row_and_column_reference(&upper)
}

/// Whether Excel takes the name for a cell in its other notation, e.g., `R1C1`, `R2`, or just `C`.
fn is_row_and_column_reference(upper: &str) -> bool {
    let skip_digits = |text: &str| text.trim_start_matches(|character: char| character.is_ascii_digit()).to_string();

    let after_row = upper.strip_prefix('R').map(skip_digits);
    let columns = after_row.as_deref().unwrap_or(upper);
    if after_row.is_some() && columns.is_empty() {
        return true;
    }

    columns.strip_prefix('C').is_some_and(|rest| skip_digits(rest).is_empty())
}