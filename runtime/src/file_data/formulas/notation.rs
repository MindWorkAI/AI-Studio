//! The notation of a formula as a workbook stores it: how it changes in another cell, which names it
//! uses, and what of it Excel never shows.

use ironcalc_base::expressions::utils::{column_to_number, number_to_column};
use unicode_normalization::char::is_combining_mark;
use unicode_normalization::UnicodeNormalization;

/// How many rows a sheet of Excel has.
const MAX_ROWS: i64 = 1_048_576;

const MAX_LETTERS_OF_A_COLUMN: usize = 3;

/// What Excel puts in front of a function it knows only since 2010 or later, and in front of the names
/// inside of `LET` and `LAMBDA`, so that an older version reads the file. It shows none of them.
const STORED_PREFIXES: [&str; 3] = ["_xlfn.", "_xlws.", "_xlpm."];

/// Where a cell lies in its sheet, counted from 0 as calamine counts.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(in crate::file_data) struct CellPosition {
    pub(in crate::file_data) row: u32,
    pub(in crate::file_data) column: u32,
}

/// The letters of a column, counted from 0.
pub(super) fn letters_of(column: u32) -> String {
    i32::try_from(column).ok().and_then(|column| number_to_column(column + 1)).unwrap_or_default()
}

/// The formula a cell gets when the one of another cell is copied into it, or `None` when a reference
/// would then leave the sheet.
///
/// Excel stores a formula which was copied downwards only once and lets the cells below refer to it.
/// calamine can put it into those cells as well, but it takes the quoted name of a sheet and names with
/// letters beyond ASCII for references: `'Q1'!A1` would become `'Q2'!A2`.
pub(in crate::file_data) fn shifted(formula: &str, from: CellPosition, to: CellPosition) -> Option<String> {
    let rows = i64::from(to.row) - i64::from(from.row);
    let columns = i64::from(to.column) - i64::from(from.column);
    let pieces = pieces_of(formula);
    let mut shifted = String::with_capacity(formula.len() + 8);

    for (index, piece) in pieces.iter().enumerate() {
        match reference_at(&pieces, index) {
            Some(reference) => reference.shifted(rows, columns)?.write_to(&mut shifted),
            None => shifted.push_str(piece.text()),
        }
    }

    Some(shifted)
}

/// The formula as Excel shows it, without the prefixes it stores.
pub(in crate::file_data) fn without_stored_prefixes(formula: &str) -> String {
    pieces_of(formula).iter().map(|piece| match piece {
        Piece::Word(word) => {
            let mut word = *word;
            while let Some(rest) = STORED_PREFIXES.iter().find_map(|prefix| word.strip_prefix(prefix)) {
                word = rest;
            }

            word
        },

        Piece::Other(text) => text,
    }).collect()
}

/// The words of a formula which may be names the workbook defines, among them its functions, since a
/// name can stand for one of the user's own.
pub(super) fn possible_names_in(formula: &str) -> Vec<&str> {
    let pieces = pieces_of(formula);
    pieces.iter().enumerate()
        .filter_map(|(index, piece)| match piece {
            Piece::Word(word) if !names_sheet_or_table(&pieces, index) => Some(*word),
            _ => None,
        })
        .collect()
}

/// A name in the form in which two equal ones match: Excel ignores the case, and a file may hold the
/// characters composed or decomposed.
pub(super) fn folded_name(name: &str) -> String {
    name.nfc().collect::<String>().to_uppercase()
}

/// A part of a formula which stands on its own.
#[derive(Debug, PartialEq)]
enum Piece<'a> {
    /// A reference, a name, a number, or the name of a function, a sheet, or a table.
    Word(&'a str),

    /// A text or the name of a sheet in quotation marks, what stands in square brackets, or a single
    /// character, such as an operator.
    Other(&'a str),
}

impl Piece<'_> {
    fn text(&self) -> &str {
        match self {
            Self::Word(text) | Self::Other(text) => text,
        }
    }
}

/// Takes a formula apart. Joined again, the pieces give the same formula.
fn pieces_of(formula: &str) -> Vec<Piece<'_>> {
    let mut pieces = Vec::new();
    let mut rest = formula;
    while let Some(first) = rest.chars().next() {
        let end = match first {
            _ if is_part_of_word(first) => rest.find(|character| !is_part_of_word(character)).unwrap_or(rest.len()),

            // A quotation mark inside is doubled, so what follows it is a further text in quotation marks:
            '"' | '\'' => rest[1..].find(first).map_or(rest.len(), |end| end + 2),
            '[' => end_of_brackets(rest),
            _ => first.len_utf8(),
        };

        let (text, remaining) = rest.split_at(end);
        pieces.push(if is_part_of_word(first) { Piece::Word(text) } else { Piece::Other(text) });
        rest = remaining;
    }

    pieces
}

/// Whether a character belongs to a word, see `Piece::Word`. A letter may be stored decomposed, as a
/// letter and its mark.
fn is_part_of_word(character: char) -> bool {
    character.is_alphanumeric() || matches!(character, '_' | '.' | '$' | '\\' | '?') || is_combining_mark(character)
}

/// Where the square brackets close with which a text starts, as for the columns of a table in
/// `Sales[[#This Row],[Price]]`. An apostrophe there takes the special meaning from the next character.
fn end_of_brackets(text: &str) -> usize {
    let mut depth = 0;
    let mut characters = text.char_indices();
    while let Some((index, character)) = characters.next() {
        match character {
            '\'' => {
                characters.next();
            },

            '[' => depth += 1,
            ']' => {
                depth -= 1;
                if depth == 0 {
                    return index + 1;
                }
            },

            _ => {},
        }
    }

    text.len()
}

/// Whether the word at an index names a sheet, as in `Data!A1` and the first one of `Jan:Dec!A1`, or a
/// table, as in `Sales[Price]`.
fn names_sheet_or_table(pieces: &[Piece<'_>], index: usize) -> bool {
    let next = text_at(pieces, index + 1);
    next == "!" || next.starts_with('[') || (next == ":" && text_at(pieces, index + 3) == "!")
}

/// The text of the piece at an index, empty behind the last one.
fn text_at<'a>(pieces: &'a [Piece<'_>], index: usize) -> &'a str {
    pieces.get(index).map_or("", Piece::text)
}

/// The reference at an index, or `None` for any other piece.
fn reference_at(pieces: &[Piece<'_>], index: usize) -> Option<Reference> {
    let Piece::Word(word) = &pieces[index] else {
        return None;
    };

    // A function may be called as a cell is, such as `LOG10(`:
    if text_at(pieces, index + 1) == "(" || names_sheet_or_table(pieces, index) {
        return None;
    }

    let reference = Reference::of(word)?;
    if reference.is_cell() {
        return Some(reference);
    }

    //
    // Whole columns and rows come in pairs only, such as `A:C` or `2:5`. Alone, the word is a name or a
    // number.
    //
    let is_counterpart = |colon: usize, other: usize| text_at(pieces, colon) == ":"
        && Reference::of(text_at(pieces, other)).is_some_and(|other| other.column.is_some() == reference.column.is_some() && other.row.is_some() == reference.row.is_some());

    (is_counterpart(index + 1, index + 2) || (index >= 2 && is_counterpart(index - 1, index - 2))).then_some(reference)
}

/// A reference to a cell, or one side of a range of whole columns or rows.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Reference {
    column: Option<Coordinate>,
    row: Option<Coordinate>,
}

/// The number of a column or row, counted from 1.
#[derive(Clone, Copy, Debug, PartialEq)]
struct Coordinate {
    /// Whether a dollar sign keeps it when the formula is copied.
    is_fixed: bool,
    number: i64,
}

impl Reference {
    fn of(word: &str) -> Option<Self> {
        let (is_column_fixed, rest) = without_dollar_sign(word);
        let (letters, rest) = rest.split_at(rest.find(|character: char| !character.is_ascii_alphabetic()).unwrap_or(rest.len()));
        if letters.is_empty() {
            return Some(Self { column: None, row: Some(row_of(rest, is_column_fixed)?) });
        }

        // The last column of a sheet is XFD. A longer word would not even fit into a number:
        if letters.len() > MAX_LETTERS_OF_A_COLUMN {
            return None;
        }

        let column = Coordinate { is_fixed: is_column_fixed, number: column_to_number(&letters.to_ascii_uppercase()).ok()?.into() };
        if rest.is_empty() {
            return Some(Self { column: Some(column), row: None });
        }

        let (is_row_fixed, digits) = without_dollar_sign(rest);
        Some(Self { column: Some(column), row: Some(row_of(digits, is_row_fixed)?) })
    }

    fn is_cell(&self) -> bool {
        self.column.is_some() && self.row.is_some()
    }

    /// The reference in a formula which is copied by a number of rows and columns, or `None` when it
    /// would leave the sheet.
    fn shifted(self, rows: i64, columns: i64) -> Option<Self> {
        let shift = |coordinate: Option<Coordinate>, by: i64| coordinate.map(|coordinate| Coordinate {
            number: if coordinate.is_fixed { coordinate.number } else { coordinate.number + by },
            ..coordinate
        });

        let shifted = Self { column: shift(self.column, columns), row: shift(self.row, rows) };
        let has_column = shifted.column.is_none_or(|column| i32::try_from(column.number).ok().and_then(number_to_column).is_some());
        let has_row = shifted.row.is_none_or(|row| (1..=MAX_ROWS).contains(&row.number));
        (has_column && has_row).then_some(shifted)
    }

    fn write_to(self, formula: &mut String) {
        if let Some(column) = self.column {
            formula.push_str(if column.is_fixed { "$" } else { "" });
            formula.push_str(&i32::try_from(column.number).ok().and_then(number_to_column).unwrap_or_default());
        }

        if let Some(row) = self.row {
            formula.push_str(if row.is_fixed { "$" } else { "" });
            formula.push_str(&row.number.to_string());
        }
    }
}

fn without_dollar_sign(word: &str) -> (bool, &str) {
    word.strip_prefix('$').map_or((false, word), |rest| (true, rest))
}

/// The row a text of digits names, if it names one.
fn row_of(digits: &str, is_fixed: bool) -> Option<Coordinate> {
    if digits.starts_with('0') || !digits.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }

    let number: i64 = digits.parse().ok()?;
    (number <= MAX_ROWS).then_some(Coordinate { is_fixed, number })
}

#[cfg(test)]
mod tests {
    use super::*;

    /// The formula of the cell C2, copied to another cell.
    fn copied(formula: &str, row: u32, column: u32) -> Option<String> {
        shifted(formula, CellPosition { row: 1, column: 2 }, CellPosition { row, column })
    }

    /// The same formula one row further down.
    fn below(formula: &str) -> String {
        copied(formula, 2, 2).unwrap_or_else(|| panic!("'{formula}' must stay on the sheet"))
    }

    #[test]
    fn a_copied_formula_moves_its_references() {
        assert_eq!(below("B2*1.19"), "B3*1.19");
        assert_eq!(below("$B2+B$2+$B$2"), "$B3+B$2+$B$2");
        assert_eq!(below("SUM(A1:B2)"), "SUM(A2:B3)");
        assert_eq!(below("SUM(2:5)+SUM($A:$C)+SUM($2:$5)"), "SUM(3:6)+SUM($A:$C)+SUM($2:$5)");
        assert_eq!(copied("SUM(A:C)+B$2+$B2", 1, 4).as_deref(), Some("SUM(C:E)+D$2+$B2"));
        assert_eq!(copied("Z1+AZ1+ZZ1", 1, 3).as_deref(), Some("AA1+BA1+AAA1"));
        assert_eq!(copied("B3", 0, 1).as_deref(), Some("A2"), "a formula is also copied upwards and to the left");
        assert_eq!(copied("B2", 1, 2).as_deref(), Some("B2"));
    }

    /// Only references move: calamine would shift some of these as well.
    #[test]
    fn everything_but_references_stays() {
        for formula in [
            r#""A1 und ""B2""""#,
            "'Q1'!$A$1+'Kosten ''A1'''!$A$1",
            "Q1!$A$1+SUM(Jan1:Dec1!$A$1)",
            "Zinssatz*Größe1*Gro\u{308}ße1*金利1*x_A1*A1.B",
            "LOG10(100)+1.5E3+2E5",
            "Sales[Price]+Sales[[#This Row],[A1]]+T1[A1]+Sales[It''s A1 ']]",
            "[1]Data!$A$1+[2]!Rate",
            "#REF!+#DIV/0!+#N/A+TRUE",
            "IF(5>3,2,1)",
            "AB+R",
        ] {
            assert_eq!(below(formula), formula);
        }

        // Next to them, references do move:
        assert_eq!(below("'Q1'!A1&\"A1\"&LOG10(A1)&Größe1&Data!A1"), "'Q1'!A2&\"A1\"&LOG10(A2)&Größe1&Data!A2");
        assert_eq!(below("SUM(A1:INDEX(A1:A9,3))"), "SUM(A2:INDEX(A2:A10,3))");
        assert_eq!(below("Sales[[#This Row],[A1]]*A1"), "Sales[[#This Row],[A1]]*A2");
        assert_eq!(below("Jan:Dec!A1"), "Jan:Dec!A2");
        assert_eq!(below("A1#"), "A2#");
    }

    #[test]
    fn a_reference_which_leaves_the_sheet_is_no_formula_to_show() {
        assert_eq!(copied("B1", 0, 2), None);
        assert_eq!(copied("A2", 1, 1), None);
        assert_eq!(below("B1048575"), "B1048576");
        assert_eq!(copied("B1048576", 2, 2), None);
        assert_eq!(copied("XFD1", 1, 3), None);

        // A number beyond the sheet is no reference in the first place:
        assert_eq!(below("XFE1+B1048577+A0+ABCD1"), "XFE1+B1048577+A0+ABCD1");
    }

    #[test]
    fn the_prefixes_excel_stores_are_left_out() {
        assert_eq!(without_stored_prefixes("_xlfn.XLOOKUP(A2,A:A,B:B)+SUM(A1)"), "XLOOKUP(A2,A:A,B:B)+SUM(A1)");
        assert_eq!(without_stored_prefixes("_xlfn._xlws.FILTER(A1:A9,B1:B9)"), "FILTER(A1:A9,B1:B9)");
        assert_eq!(without_stored_prefixes("_xlfn.LET(_xlpm.x,1,_xlpm.x+1)"), "LET(x,1,x+1)");
        assert_eq!(without_stored_prefixes(r#""_xlfn.A"&'_xlfn.B'!A1"#), r#""_xlfn.A"&'_xlfn.B'!A1"#, "a text stays as it is");
    }

    #[test]
    fn the_words_which_may_be_names_are_found() {
        assert_eq!(possible_names_in(r#"B2*Zinssatz+Eingaben!Größe-"Rate"&'Rate'!A1+Sales[Rate]"#), vec!["B2", "Zinssatz", "Größe", "A1"]);
        assert_eq!(possible_names_in("MeineFunktion(金利)"), vec!["MeineFunktion", "金利"]);
        assert_eq!(folded_name("Größe"), folded_name("GRO\u{308}ßE"));
    }

    #[test]
    fn columns_have_their_letters() {
        assert_eq!(letters_of(0), "A");
        assert_eq!(letters_of(27), "AB");
        assert_eq!(letters_of(16_383), "XFD");
    }

    /// Whatever a file holds, taking a formula apart loses nothing.
    #[test]
    fn a_broken_formula_stays_as_it_is() {
        for formula in ["", "\"offen", "'offen", "[offen", "['", "((", "日本'", "A1:", ":A1", "$", "$$1", "\u{308}"] {
            assert_eq!(pieces_of(formula).iter().map(Piece::text).collect::<String>(), formula);
            assert!(shifted(formula, CellPosition { row: 0, column: 0 }, CellPosition { row: 1, column: 0 }).is_some());
        }
    }
}