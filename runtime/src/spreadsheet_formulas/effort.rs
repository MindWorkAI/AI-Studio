//! Estimates what the formulas of a table cost before anything is computed.
//!
//! The library we compute with knows no limits: it cannot be interrupted, and forty rows of `=A1&A1`
//! would fill the memory of any computer. So both the work and the longest possible texts are
//! estimated first, and a table which could take too much of either is refused.

use ironcalc_base::expressions::parser::Node;
use ironcalc_base::language::get_default_language;

use super::dependencies::FormulaCell;
use super::formula::{area_of, input_of_alias};
use super::functions::{self, Function, ResultText};
use super::issue::{Finding, FormulaIssue, FormulaIssueCode};
use super::sheet::{Area, CellValue, Position, Sheet};

/// The most work all formulas of a table may cause, in units of reading one short cell.
pub(super) const MAX_EFFORT: u64 = 100_000_000;

/// The work of reading, checking, and computing one character of a formula, whatever it does.
const EFFORT_PER_FORMULA_CHARACTER: u64 = 64;

/// The most characters a text may get while a formula puts it together.
const MAX_TEXT_CHARACTERS: u64 = 1_000_000;

/// The most characters of all texts the formulas of a table put together.
const MAX_ALL_TEXT_CHARACTERS: u64 = 50_000_000;

/// The most characters of a number, a date, or a boolean as a text.
const SHORT_TEXT_CHARACTERS: u64 = 32;

/// A cell takes one unit of work more for each time its text is as long as this.
const CHARACTERS_PER_EFFORT: u64 = 64;

/// How many steps a search takes for one unit of work. In the worst case, it compares each character of
/// the one text with each character of the other one, e.g., when `*` and `?` stand for any characters.
const COMPARISONS_PER_EFFORT: u64 = 32;

/// How many characters are copied for one unit of work. The library puts a text together by copying all
/// of it for each further cell.
const COPIED_CHARACTERS_PER_EFFORT: u64 = 1_024;

/// How long the texts of all cells can be, those of the formulas included.
pub(super) struct TextLengths<'a> {
    sheet: &'a Sheet,
    input_lengths: Vec<u64>,

    /// The lengths, column by column.
    lengths: Vec<u64>,

    /// The characters of all texts which the formulas put together.
    total: u64,

    /// The work of searching texts and of putting them together, in units of reading one short cell.
    text_effort: u64,
}

/// How long the texts of an argument can be.
#[derive(Clone, Copy, Default)]
struct ArgumentLength {
    /// The longest text, which is the only one unless the argument is a range.
    longest: u64,

    /// All texts together.
    all: u64,

    /// All texts together, without those of numbers and booleans. No search compares these by their
    /// characters.
    searchable: u64,

    /// How many texts there are.
    count: u64,
}

impl<'a> TextLengths<'a> {
    /// Estimates the lengths. The order has to put each formula behind those it reads.
    pub(super) fn estimate(sheet: &'a Sheet, inputs: &[CellValue], formulas: &[FormulaCell], order: &[usize]) -> Result<Self, FormulaIssue> {
        let mut lengths = Self {
            sheet,
            input_lengths: inputs.iter().map(length_of).collect(),
            lengths: vec![0; sheet.row_count() * sheet.column_count()],
            total: 0,
            text_effort: 0,
        };

        for (position, value) in sheet.cells() {
            let index = lengths.index_of(position);
            lengths.lengths[index] = length_of(value);
        }

        for index in order {
            let cell = &formulas[*index];
            let length = lengths.length_of_node(&cell.formula.node, cell.position).map_err(|finding| finding.in_cell(cell.position))?;
            let index = lengths.index_of(cell.position);
            lengths.lengths[index] = length;
        }

        Ok(lengths)
    }

    fn index_of(&self, position: Position) -> usize {
        (position.column - 1) * self.sheet.row_count() + position.row - 1
    }

    /// The length of the text which a part of a formula can return at most.
    fn length_of_node(&mut self, node: &Node, cell: Position) -> Result<u64, Finding> {
        let length = match node {
            Node::StringKind(text) => text.chars().count() as u64,
            Node::DefinedNameKind((name, ..)) => self.length_of_input(name),
            Node::ReferenceKind { .. } | Node::RangeKind { .. } => {
                self.area_of(node, cell).cells().map(|position| self.lengths[self.index_of(position)]).max().unwrap_or(0)
            },
            Node::OpConcatenateKind { left, right } => self.length_of_node(left, cell)?.saturating_add(self.length_of_node(right, cell)?),
            Node::OpSumKind { left, right, .. }
            | Node::OpProductKind { left, right, .. }
            | Node::OpPowerKind { left, right }
            | Node::CompareKind { left, right, .. } => {
                self.length_of_operand(left, cell)?;
                self.length_of_operand(right, cell)?;
                SHORT_TEXT_CHARACTERS
            },
            Node::UnaryKind { right, .. } => {
                self.length_of_operand(right, cell)?;
                SHORT_TEXT_CHARACTERS
            },
            Node::FunctionKind { kind, args } => match functions::find(&kind.to_localized_name(get_default_language())) {
                Some(function) => self.length_of_call(function, args, cell)?,
                None => SHORT_TEXT_CHARACTERS,
            },
            _ => SHORT_TEXT_CHARACTERS,
        };

        if length > SHORT_TEXT_CHARACTERS && !matches!(node, Node::ReferenceKind { .. } | Node::RangeKind { .. }) {
            self.total = self.total.saturating_add(length);
        }

        if length > MAX_TEXT_CHARACTERS || self.total > MAX_ALL_TEXT_CHARACTERS {
            return Err(Finding::new(FormulaIssueCode::TextGrowsTooLarge, ""));
        }

        Ok(length)
    }

    /// Like [`Self::length_of_node`], for a part whose own text does not count, only the texts within it.
    fn length_of_operand(&mut self, node: &Node, cell: Position) -> Result<(), Finding> {
        if !matches!(node, Node::ReferenceKind { .. } | Node::RangeKind { .. }) {
            self.length_of_node(node, cell)?;
        }

        Ok(())
    }

    fn length_of_call(&mut self, function: &Function, arguments: &[Node], cell: Position) -> Result<u64, Finding> {
        let is_searching = (0..arguments.len()).any(|index| function.searched_argument(index).is_some());
        if function.result_text == ResultText::Short && !is_searching {
            for argument in arguments {
                self.length_of_operand(argument, cell)?;
            }

            return Ok(SHORT_TEXT_CHARACTERS);
        }

        let mut lengths = Vec::with_capacity(arguments.len());
        for argument in arguments {
            lengths.push(self.length_of_argument(argument, cell)?);
        }

        let length = |index: usize| lengths.get(index).copied().unwrap_or_default();
        let longest = lengths.iter().map(|length| length.longest).max().unwrap_or(0);
        let all = lengths.iter().fold(0_u64, |all, length| all.saturating_add(length.all));
        let count: u64 = lengths.iter().map(|length| length.count).sum();

        for (index, pattern) in lengths.iter().enumerate() {
            if let Some(searched) = function.searched_argument(index) {
                let comparisons = pattern.searchable.saturating_mul(length(searched).searchable);
                self.text_effort = self.text_effort.saturating_add(comparisons / COMPARISONS_PER_EFFORT);
            }
        }

        if function.result_text == ResultText::AllArguments {
            self.text_effort = self.text_effort.saturating_add(all.saturating_mul(count) / COPIED_CHARACTERS_PER_EFFORT);
        }

        Ok(match function.result_text {
            ResultText::Short => SHORT_TEXT_CHARACTERS,
            ResultText::LongestArgument => longest,
            ResultText::AllArguments => all,
            ResultText::Joined => all.saturating_add(length(0).longest.saturating_mul(count)),
            ResultText::Substituted => length(0).longest.saturating_add(length(0).longest.saturating_mul(length(2).longest)),
            ResultText::ChangedCase => longest.saturating_mul(3),
        })
    }

    fn length_of_argument(&mut self, node: &Node, cell: Position) -> Result<ArgumentLength, Finding> {
        if !matches!(node, Node::ReferenceKind { .. } | Node::RangeKind { .. }) {
            let length = self.length_of_node(node, cell)?;
            let searchable = if matches!(node, Node::NumberKind(_) | Node::BooleanKind(_)) { 0 } else { length };
            return Ok(ArgumentLength { longest: length, all: length, searchable, count: 1 });
        }

        Ok(self.area_of(node, cell).cells().fold(ArgumentLength::default(), |sum, position| {
            let length = self.lengths[self.index_of(position)];
            let is_text = matches!(self.sheet.cell(position), CellValue::Text(_) | CellValue::Formula(_));
            ArgumentLength {
                longest: sum.longest.max(length),
                all: sum.all.saturating_add(length),
                searchable: sum.searchable.saturating_add(if is_text { length } else { 0 }),
                count: sum.count + 1,
            }
        }))
    }

    fn length_of_input(&self, alias: &str) -> u64 {
        input_of_alias(alias).and_then(|index| self.input_lengths.get(index)).copied().unwrap_or(SHORT_TEXT_CHARACTERS)
    }

    /// The cells of a reference. The check of the formula made sure that all of them exist.
    fn area_of(&self, node: &Node, cell: Position) -> Area {
        area_of(self.sheet, cell, node).unwrap_or(Area::of_cell(cell))
    }
}

/// The work of all formulas regardless of the cells they read. Even reading them takes a while, so this
/// tells whether to begin at all.
pub(super) fn effort_of_reading(sheet: &Sheet) -> u64 {
    let characters: u64 = sheet
        .cells()
        .map(|(_, value)| if let CellValue::Formula(formula) = value { formula.len() as u64 } else { 0 })
        .sum();

    characters.saturating_mul(EFFORT_PER_FORMULA_CHARACTER)
}

/// The work of all formulas, in units of reading one short cell. Without the lengths of the texts, every
/// cell counts as a short one.
pub(super) fn effort_of(sheet: &Sheet, formulas: &[FormulaCell], lengths: Option<&TextLengths>) -> u64 {
    // For each column, the effort of all cells above a row, so that a range takes two lookups per column:
    let rows = sheet.row_count();
    let mut sums = vec![0_u64; (rows + 1) * sheet.column_count()];
    for column in 0..sheet.column_count() {
        for row in 0..rows {
            let length = lengths.map_or(0, |lengths| lengths.lengths[column * rows + row]);
            let start = column * (rows + 1);
            sums[start + row + 1] = sums[start + row] + 1 + length / CHARACTERS_PER_EFFORT;
        }
    }

    let effort_of_area = |area: Area| -> u64 {
        (area.first.column - 1..area.last.column)
            .map(|column| {
                let start = column * (rows + 1);
                sums[start + area.last.row] - sums[start + area.first.row - 1]
            })
            .sum()
    };

    let effort = effort_of_reading(sheet).saturating_add(lengths.map_or(0, |lengths| lengths.text_effort));
    formulas.iter().fold(effort, |effort, cell| {
        let reading: u64 = cell.formula.readings.iter().fold(0, |effort, reading| {
            effort.saturating_add(effort_of_area(reading.area).saturating_mul(u64::from(reading.passes)))
        });

        effort.saturating_add(reading).saturating_add(cell.formula.fixed_effort)
    })
}

/// The length of the text of a cell which holds no formula.
fn length_of(value: &CellValue) -> u64 {
    match value {
        CellValue::Empty | CellValue::Formula(_) => 0,
        CellValue::Number(_) | CellValue::Boolean(_) => SHORT_TEXT_CHARACTERS,
        CellValue::Text(text) => text.chars().count() as u64,
    }
}