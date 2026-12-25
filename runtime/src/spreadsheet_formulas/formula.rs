//! Reads a formula and checks that it does nothing but compute with the cells of its table.
//!
//! The formulas come from a model, so everything is refused which is not known to be fine. A formula
//! which passes means the same to Excel as it does to the library we compute with, and it can neither
//! load anything nor reach a cell outside the table.

use std::collections::HashMap;
use std::sync::LazyLock;

use ironcalc_base::expressions::parser::stringify::to_excel_string;
use ironcalc_base::expressions::parser::{Node, Parser, new_parser_english};
use ironcalc_base::expressions::types::CellReferenceRC;
use ironcalc_base::language::get_default_language;
use regex::Regex;
use unicode_normalization::UnicodeNormalization;

use super::functions::{self, Argument, Function};
use super::issue::{Finding, FormulaIssueCode};
use super::names::find_input;
use super::sheet::{Area, CellValue, Position, Sheet, describe_area};

/// The most characters a formula can have in Excel.
const MAX_FORMULA_CHARACTERS: usize = 8_192;

/// The most levels of nesting in a formula of Excel.
const MAX_NESTING_LEVELS: usize = 64;

/// The most characters a text within a formula can have in Excel.
const MAX_TEXT_CHARACTERS: usize = 255;

/// The last row of a sheet in Excel. A whole column, such as `B:B`, reaches down to it.
const LAST_ROW: i32 = 1_048_576;

/// The last column of a sheet in Excel. A whole row, such as `5:5`, reaches up to it.
const LAST_COLUMN: i32 = 16_384;

/// The name of the sheet with the table while we compute. The file may call it something else, since
/// no formula names a sheet.
pub(super) const TABLE_SHEET: &str = "Table";

/// The name of the sheet with the input values while we compute.
pub(super) const INPUT_SHEET: &str = "Inputs";

/// Texts which stand for a number with decimals or for a date. In an English Excel, "1.5" is a number;
/// in a German one, it is the first of May.
static AMBIGUOUS_NUMBER: LazyLock<Regex> =
    LazyLock::new(|| Regex::new(r"^\s*[-+]?\d*[.,/]\d[\d.,/]*\s*%?\s*$").expect("the expression is valid"));

/// Some cells a formula reads.
#[derive(Debug, Clone, Copy)]
pub(super) struct Reading {
    pub(super) area: Area,

    /// How many times the formula goes through the cells, roughly.
    pub(super) passes: u32,
}

/// A formula which may be computed and written into a file.
#[derive(Debug)]
pub(super) struct CheckedFormula {
    /// The parts of the formula. The names of input values are replaced, see [`input_of_alias`].
    pub(super) node: Node,

    /// The formula in the notation of the file, without an equals sign.
    pub(super) file_text: String,

    pub(super) readings: Vec<Reading>,

    /// The ranges whose cells the formula turns into text one by one.
    pub(super) joined_areas: Vec<Area>,

    /// The work of its functions regardless of the cells they read.
    pub(super) fixed_effort: u64,
}

/// Reads and checks the formulas of one table.
pub(super) struct FormulaChecker<'a> {
    sheet: &'a Sheet,
    input_names: &'a [String],
    parser: Parser<'static>,
}

impl<'a> FormulaChecker<'a> {
    /// Prepares the check. The names are those of the input values, in the order of their rows.
    pub(super) fn new(sheet: &'a Sheet, input_names: &'a [String]) -> Self {
        let sheets = vec![TABLE_SHEET.to_string(), INPUT_SHEET.to_string()];
        let aliases = (0..input_names.len())
            .map(|index| (alias_of(index), None, format!("{INPUT_SHEET}!$A${}", index + 1)))
            .collect();

        Self {
            sheet,
            input_names,
            parser: new_parser_english(sheets, aliases, HashMap::new()),
        }
    }

    pub(super) fn check(&mut self, formula: &str, cell: Position) -> Result<CheckedFormula, Finding> {
        let formula: String = formula.trim().nfc().collect();
        if formula.encode_utf16().count() > MAX_FORMULA_CHARACTERS {
            return Err(Finding::new(FormulaIssueCode::FormulaTooLong, ""));
        }

        // The parser calls itself for every parenthesis, so this comes first:
        check_parentheses(&formula)?;

        // The parser stops at the end of what it understands and drops the rest without a word: `A2–B2`,
        // with a dash instead of a minus, would become `A2`. Within parentheses, it reports such a rest.
        let context = context_of(cell);
        let readable = replace_names(formula.strip_prefix('=').unwrap_or(&formula), self.input_names)?;
        let node = self.parser.parse(&format!("({})", readable.text), &context);
        let mut inspection = Inspection {
            sheet: self.sheet,
            cell,
            readings: Vec::new(),
            joined_areas: Vec::new(),
            fixed_effort: 0,
        };

        inspection.check(&node, &Place::RESULT).map_err(|finding| finding.map_character(|position| readable.original_character(position)))?;

        let file_text = write_for_file(&to_excel_string(&node, &context), self.input_names);
        if file_text.encode_utf16().count() >= MAX_FORMULA_CHARACTERS {
            return Err(Finding::new(FormulaIssueCode::FormulaTooLong, ""));
        }

        Ok(CheckedFormula {
            node,
            file_text,
            readings: inspection.readings,
            joined_areas: inspection.joined_areas,
            fixed_effort: inspection.fixed_effort,
        })
    }
}

/// The cell from which the parser counts relative references.
pub(super) fn context_of(cell: Position) -> CellReferenceRC {
    CellReferenceRC {
        sheet: TABLE_SHEET.to_string(),
        row: cell.row as i32,
        column: cell.column as i32,
    }
}

/// Where in a formula something stands, which decides what it may be.
#[derive(Clone, Copy)]
struct Place<'a> {
    argument: Argument,

    /// Whether this is part of an expression over whole ranges, as in `SUMPRODUCT`.
    in_array: bool,

    /// How many times the function around it goes through its cells.
    passes: u32,

    /// The function or the operator around it, for the issue.
    owner: &'a str,
}

impl<'a> Place<'a> {
    /// The place of the whole formula, whose result has to fit into one cell.
    const RESULT: Place<'static> = Place { argument: Argument::Value, in_array: false, passes: 1, owner: "=" };

    /// The place of what an operator computes with.
    fn operand(&self, argument: Argument, operator: &'a str) -> Place<'a> {
        Place { argument, in_array: self.in_array, passes: self.passes, owner: operator }
    }

    fn takes_ranges(&self) -> bool {
        self.in_array || !matches!(self.argument, Argument::Value | Argument::Text | Argument::Criterion | Argument::CellPosition)
    }

    fn needs_ranges(&self) -> bool {
        matches!(self.argument, Argument::Range | Argument::Position | Argument::CellPosition)
    }

    /// Whether the function reads the content of cells here, rather than only their position.
    fn reads_cells(&self) -> bool {
        !matches!(self.argument, Argument::Position | Argument::CellPosition)
    }
}

/// Goes through a formula and collects what it reads.
struct Inspection<'a> {
    sheet: &'a Sheet,
    cell: Position,
    readings: Vec<Reading>,
    joined_areas: Vec<Area>,
    fixed_effort: u64,
}

impl Inspection<'_> {
    fn check(&mut self, node: &Node, place: &Place) -> Result<(), Finding> {
        match node {
            Node::ReferenceKind { .. } | Node::RangeKind { .. } => return self.check_reference(node, place),
            Node::WrongReferenceKind { .. } | Node::WrongRangeKind { .. } => return Err(Finding::new(FormulaIssueCode::OtherSheet, "")),
            Node::ParseErrorKind { position, .. } => return Err(Finding::new(FormulaIssueCode::SyntaxError, "").at_character(*position)),
            Node::NamedFunctionKind { name, .. } => return Err(Finding::new(FormulaIssueCode::FunctionNotAvailable, name.to_uppercase())),
            Node::NamedVariableKind { name, .. } | Node::TableNameKind(name) => return Err(Finding::new(FormulaIssueCode::UnknownName, name)),
            Node::OpRangeKind { .. } => return Err(not_supported(":")),
            Node::ArrayKind(_) => return Err(not_supported("{ }")),
            Node::ImplicitIntersection { .. } => return Err(not_supported("@")),
            Node::SpillRangeOperator { .. } => return Err(not_supported("#")),
            Node::LambdaDefKind { .. } | Node::LambdaCallKind { .. } => return Err(Finding::new(FormulaIssueCode::FunctionNotAvailable, "LAMBDA")),
            Node::ErrorKind(error) => return Err(not_supported(&error.to_string())),
            _ => {},
        }

        // Everything below is a value, not a range:
        if place.needs_ranges() {
            return Err(Finding::new(FormulaIssueCode::RangeRequired, place.owner));
        }

        match node {
            Node::BooleanKind(_) | Node::DefinedNameKind(_) => Ok(()),
            Node::NumberKind(number) if number.is_finite() => Ok(()),
            Node::NumberKind(_) => Err(not_supported("a number which is too large")),
            Node::StringKind(text) => check_text(text, place),
            Node::EmptyArgKind if place.argument == Argument::Value && !place.in_array => Ok(()),
            Node::EmptyArgKind => Err(Finding::new(FormulaIssueCode::ArgumentMissing, place.owner)),

            Node::OpConcatenateKind { left, right } => {
                let operand = place.operand(Argument::Text, "&");
                self.check(left, &operand)?;
                self.check(right, &operand)
            },

            Node::OpSumKind { kind, left, right } => self.check_operands(left, right, &kind.to_string(), place),
            Node::OpProductKind { kind, left, right } => self.check_operands(left, right, &kind.to_string(), place),
            Node::OpPowerKind { left, right } => self.check_operands(left, right, "^", place),
            Node::UnaryKind { right, .. } => {
                let operand = place.operand(Argument::Value, "-");
                self.check(right, &operand)?;
                self.check_number(right)
            },

            Node::CompareKind { kind, left, right } => {
                let operator = kind.to_string();
                let operand = place.operand(Argument::Value, &operator);
                self.check(left, &operand)?;
                self.check(right, &operand)
            },

            Node::FunctionKind { kind, args } => {
                let name = kind.to_localized_name(get_default_language());
                let Some(function) = functions::find(&name) else {
                    return Err(Finding::new(FormulaIssueCode::FunctionNotAvailable, name));
                };

                self.check_call(function, args, place)
            },

            _ => Err(not_supported("")),
        }
    }

    /// Checks what an operator computes with, such as `+`.
    fn check_operands(&mut self, left: &Node, right: &Node, operator: &str, place: &Place) -> Result<(), Finding> {
        let operand = place.operand(Argument::Value, operator);
        for node in [left, right] {
            self.check(node, &operand)?;
            self.check_number(node)?;
        }

        Ok(())
    }

    /// Refuses a text in a calculation which each language of Excel takes for another number.
    fn check_number(&self, node: &Node) -> Result<(), Finding> {
        let text = match node {
            Node::StringKind(text) => Some(text),
            Node::ReferenceKind { .. } => match self.area_of(node).map(|area| self.sheet.cell(area.first)) {
                Ok(CellValue::Text(text)) => Some(text),
                _ => None,
            },
            _ => None,
        };

        match text {
            Some(text) if AMBIGUOUS_NUMBER.is_match(text) => Err(Finding::new(FormulaIssueCode::DependsOnLanguage, text)),
            _ => Ok(()),
        }
    }

    fn check_reference(&mut self, node: &Node, place: &Place) -> Result<(), Finding> {
        let area = self.area_of(node)?;
        let is_range = matches!(node, Node::RangeKind { .. });
        if is_range && !place.takes_ranges() {
            return Err(Finding::new(FormulaIssueCode::RangeNotAllowed, place.owner));
        }

        if place.reads_cells() {
            self.readings.push(Reading { area, passes: place.passes });
        }

        if is_range && matches!(place.argument, Argument::Text | Argument::TextCells) {
            self.joined_areas.push(area);
        }

        Ok(())
    }

    fn check_call(&mut self, function: &Function, arguments: &[Node], place: &Place) -> Result<(), Finding> {
        if !function.accepts_argument_count(arguments.len()) {
            return Err(Finding::new(FormulaIssueCode::WrongArgumentCount, function.name));
        }

        self.fixed_effort += function.fixed_effort;
        for (index, node) in arguments.iter().enumerate() {
            let Some(argument) = function.argument(index) else {
                return Err(Finding::new(FormulaIssueCode::WrongArgumentCount, function.name));
            };

            let is_array = argument == Argument::Array;
            self.check(node, &Place {
                argument: if is_array { Argument::Value } else { argument },
                in_array: is_array || (place.in_array && function.takes_arrays),
                passes: place.passes.saturating_mul(function.passes),
                owner: function.name,
            })?;
        }

        self.check_shapes(function, arguments)
    }

    /// Checks that ranges fit together, and that a lookup cannot return several cells.
    fn check_shapes(&self, function: &Function, arguments: &[Node]) -> Result<(), Finding> {
        let area = |index: usize| arguments.get(index).and_then(|node| self.area_of(node).ok());
        let must_match = |first: usize, others: &mut dyn Iterator<Item = usize>| {
            let Some(expected) = area(first) else {
                return Ok(());
            };

            for other in others {
                if area(other).is_some_and(|other| !other.has_shape_of(&expected)) {
                    return Err(Finding::new(FormulaIssueCode::RangesDiffer, function.name));
                }
            }

            Ok(())
        };

        let must_be_line = |index: usize| {
            if area(index).is_none_or(|area| area.is_line()) {
                Ok(())
            } else {
                Err(Finding::new(FormulaIssueCode::LineRequired, function.name))
            }
        };

        match function.name {
            // Excel would silently read cells beyond a smaller second range:
            "SUMIF" | "AVERAGEIF" => must_match(0, &mut std::iter::once(2)),
            "SUMIFS" | "AVERAGEIFS" | "MAXIFS" | "MINIFS" => must_match(0, &mut (1..arguments.len()).step_by(2)),
            "COUNTIFS" => must_match(0, &mut (2..arguments.len()).step_by(2)),
            "CORREL" | "COVARIANCE.P" | "COVARIANCE.S" | "INTERCEPT" | "RSQ" | "SLOPE" | "XIRR" => must_match(0, &mut std::iter::once(1)),
            "FORECAST.LINEAR" | "XNPV" => must_match(1, &mut std::iter::once(2)),

            // With a block of cells on either side, the result would be a whole row or column:
            "XLOOKUP" => {
                must_be_line(1)?;
                must_be_line(2)?;
                must_match(1, &mut std::iter::once(2))
            },
            "MATCH" | "XMATCH" => must_be_line(1),
            "INDEX" if arguments.len() == 2 => must_be_line(0),
            _ => Ok(()),
        }
    }

    fn area_of(&self, node: &Node) -> Result<Area, Finding> {
        area_of(self.sheet, self.cell, node)
    }
}

/// The cells which a reference in the formula of a cell means. All of them have to be cells of the table.
pub(super) fn area_of(sheet: &Sheet, cell: Position, node: &Node) -> Result<Area, Finding> {
    let origin = (cell.row as i32, cell.column as i32);
    let absolute = |is_absolute: bool, value: i32, origin: i32| if is_absolute { value } else { value + origin };

    let (first, last) = match node {
        Node::ReferenceKind { sheet_name: None, absolute_row, absolute_column, row, column, .. } => {
            let corner = (absolute(*absolute_row, *row, origin.0), absolute(*absolute_column, *column, origin.1));
            (corner, corner)
        },
        Node::RangeKind {
            sheet_name: None,
            absolute_row1,
            absolute_column1,
            row1,
            column1,
            absolute_row2,
            absolute_column2,
            row2,
            column2,
            ..
        } => (
            (absolute(*absolute_row1, *row1, origin.0), absolute(*absolute_column1, *column1, origin.1)),
            (absolute(*absolute_row2, *row2, origin.0), absolute(*absolute_column2, *column2, origin.1)),
        ),
        _ => return Err(Finding::new(FormulaIssueCode::OtherSheet, "")),
    };

    // A whole column or a whole row ends with the table:
    let rows = sheet.row_count() as i32;
    let columns = sheet.column_count() as i32;
    let last_row = if first.0 == 1 && last.0 == LAST_ROW { rows } else { last.0 };
    let last_column = if first.1 == 1 && last.1 == LAST_COLUMN { columns } else { last.1 };

    let is_inside = first.0 >= 1 && first.1 >= 1 && first.0 <= last_row && first.1 <= last_column && last_row <= rows && last_column <= columns;
    if !is_inside {
        return Err(Finding::new(FormulaIssueCode::OutsideTable, describe_area(first, last)));
    }

    Ok(Area {
        first: Position { row: first.0 as usize, column: first.1 as usize },
        last: Position { row: last_row as usize, column: last_column as usize },
    })
}

fn not_supported(subject: &str) -> Finding {
    Finding::new(FormulaIssueCode::NotSupported, subject)
}

fn check_text(text: &str, place: &Place) -> Result<(), Finding> {
    if text.encode_utf16().count() > MAX_TEXT_CHARACTERS {
        return Err(Finding::new(FormulaIssueCode::TextTooLong, ""));
    }

    let condition = text.trim_start_matches(['<', '>', '=']);
    if place.argument == Argument::Criterion && AMBIGUOUS_NUMBER.is_match(condition) {
        return Err(Finding::new(FormulaIssueCode::DependsOnLanguage, text));
    }

    Ok(())
}

/// Checks that every parenthesis of a formula has its counterpart, and that they are not nested too deeply.
/// Those within texts do not count.
fn check_parentheses(formula: &str) -> Result<(), Finding> {
    let mut levels = 0_usize;
    for piece in pieces_of(formula) {
        let Piece::Other(text) = piece else {
            continue;
        };

        if text.starts_with(['"', '\'']) {
            continue;
        }

        for character in text.chars() {
            match character {
                '(' | '{' | '[' => levels += 1,
                ')' | '}' | ']' => levels = levels.checked_sub(1).ok_or_else(|| Finding::new(FormulaIssueCode::SyntaxError, ")"))?,
                _ => {},
            }

            if levels > MAX_NESTING_LEVELS {
                return Err(Finding::new(FormulaIssueCode::NestedTooDeeply, ""));
            }
        }
    }

    if levels > 0 { Err(Finding::new(FormulaIssueCode::SyntaxError, "(")) } else { Ok(()) }
}

/// A formula in which every name is one the parser can read.
struct ReadableFormula {
    text: String,

    /// For each character of the text, which character of the original formula it comes from.
    origins: Vec<usize>,
}

impl ReadableFormula {
    /// The character of the original formula at which the parser stopped, counted from 1 and with the
    /// equals sign.
    ///
    /// The parser counts the parenthesis we put in front, and it names the character after the part it
    /// could not read. For some issues, it names no character but the first one.
    fn original_character(&self, position: usize) -> Option<usize> {
        let index = position.checked_sub(2)?.min(self.origins.len().checked_sub(1)?);
        self.origins.get(index).map(|origin| origin + 2)
    }
}

/// The name an input value has while a formula is read. No input value can have such a name itself.
fn alias_of(index: usize) -> String {
    format!("_xl_input_{}_", index + 1)
}

/// The index of the input value which has the alias.
pub(super) fn input_of_alias(word: &str) -> Option<usize> {
    let number: usize = word.strip_prefix("_xl_input_")?.strip_suffix('_')?.parse().ok()?;
    number.checked_sub(1)
}

/// Replaces the names of input values, since the parser refuses every name which starts with a letter
/// beyond ASCII, such as `Überschuss`.
fn replace_names(formula: &str, input_names: &[String]) -> Result<ReadableFormula, Finding> {
    let mut readable = ReadableFormula { text: String::with_capacity(formula.len()), origins: Vec::with_capacity(formula.len()) };
    let mut position = 0;
    for piece in pieces_of(formula) {
        let (text, replacement) = match piece {
            Piece::Word { text, next } => {
                let is_name = !matches!(next, Some('(' | '!'));
                let input = if is_name { find_input(input_names, text) } else { None };
                if input_of_alias(text).is_some() {
                    return Err(Finding::new(FormulaIssueCode::UnknownName, text));
                }

                if input.is_none() && text.starts_with(|first: char| first.is_alphabetic() && !first.is_ascii()) {
                    return Err(match next {
                        Some('(') => Finding::new(FormulaIssueCode::FunctionNotAvailable, text.to_uppercase()),
                        Some('!') => Finding::new(FormulaIssueCode::OtherSheet, ""),
                        _ => Finding::new(FormulaIssueCode::UnknownName, text),
                    });
                }

                (text, input.map(alias_of))
            },
            Piece::Other(text) => (text, None),
        };

        let length = text.chars().count();
        match replacement {
            Some(alias) => {
                readable.origins.extend(std::iter::repeat_n(position, alias.chars().count()));
                readable.text.push_str(&alias);
            },
            None => {
                readable.origins.extend(position..position + length);
                readable.text.push_str(text);
            },
        }

        position += length;
    }

    Ok(readable)
}

/// Turns what the library writes into what Excel expects in a file.
///
/// - Excel stores a function it knows only since 2010 or later as, e.g., `_xlfn.XLOOKUP`. The library
///   leaves the prefix out for some of them, such as `DAYS`.
/// - The names of input values come back.
/// - The exponent of a number is an uppercase `E`.
fn write_for_file(formula: &str, input_names: &[String]) -> String {
    let mut written = String::with_capacity(formula.len());
    for piece in pieces_of(formula) {
        let (text, next) = match piece {
            Piece::Word { text, next } => (text, next),
            Piece::Other(text) => {
                written.push_str(text);
                continue;
            },
        };

        if next == Some('(') {
            let name = text.trim_start_matches("_xlfn.").trim_start_matches("_xlws.");
            match functions::find(name) {
                Some(function) if function.is_recent => written.push_str(&format!("_xlfn.{name}")),
                Some(_) => written.push_str(name),
                None => written.push_str(text),
            }
        } else if let Some(name) = input_of_alias(text).and_then(|index| input_names.get(index)) {
            written.push_str(name);
        } else if text.starts_with(|first: char| first.is_ascii_digit()) {
            written.push_str(&text.to_uppercase());
        } else {
            written.push_str(text);
        }
    }

    written
}

/// A part of a formula which stands on its own when its names are replaced.
enum Piece<'a> {
    /// Letters, digits, periods, and underscores: a name, a reference, or a number.
    Word { text: &'a str, next: Option<char> },

    /// Everything else, such as an operator or a text with its quotation marks.
    Other(&'a str),
}

/// Takes a formula apart into words and everything between them.
fn pieces_of(formula: &str) -> impl Iterator<Item = Piece<'_>> {
    let is_word = |character: char| character.is_alphanumeric() || character == '_' || character == '.';
    let mut rest = formula;
    std::iter::from_fn(move || {
        let first = rest.chars().next()?;
        if is_word(first) {
            let end = rest.find(|character| !is_word(character)).unwrap_or(rest.len());
            let (text, remaining) = rest.split_at(end);
            rest = remaining;
            return Some(Piece::Word { text, next: remaining.chars().next() });
        }

        // The name of another sheet may stand in single quotation marks:
        let end = if first == '"' || first == '\'' {
            rest[1..].find(first).map_or(rest.len(), |end| end + 2)
        } else {
            rest.find(|character| is_word(character) || character == '"' || character == '\'').unwrap_or(rest.len())
        };

        let (text, remaining) = rest.split_at(end);
        rest = remaining;
        Some(Piece::Other(text))
    })
}