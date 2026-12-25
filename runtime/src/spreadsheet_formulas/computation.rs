//! Computes checked formulas with the library IronCalc.

use std::collections::HashMap;

use chrono::{Local, NaiveDate, Timelike};
use ironcalc_base::Model;
use ironcalc_base::expressions::parser::stringify::to_english_string;
use ironcalc_base::expressions::parser::{Node, Parser, new_parser_english};
use ironcalc_base::expressions::token::Error;
use ironcalc_base::language::get_default_language;
use ironcalc_base::types::{Cell, FormulaValue};

use super::dependencies::FormulaCell;
use super::formula::{INPUT_SHEET, TABLE_SHEET, area_of, context_of, input_of_alias};
use super::functions::{self, Argument, ArgumentLimit, ResultText};
use super::sheet::{CellValue, Position, Sheet};

/// The index of the sheet with the table.
const TABLE_SHEET_INDEX: u32 = 0;

/// The index of the sheet with the input values.
const INPUT_SHEET_INDEX: u32 = 1;

/// The day which Excel counts as number 0, for every date after February 1900.
const FIRST_DAY: NaiveDate = NaiveDate::from_ymd_opt(1899, 12, 30).expect("the date exists");

/// An expression which results in `#NUM!`. It takes the place of a value beyond the limit of a function.
const TOO_LARGE: &str = "SQRT(-1)";

/// What a formula results in.
#[derive(Debug, Clone, PartialEq)]
pub(super) enum Outcome {
    Value(CellValue),

    /// An error as Excel shows it, e.g., `#DIV/0!`.
    Error(String),

    /// The formula fills more than its own cell.
    SeveralCells,
}

/// Computes all formulas of the table and returns one outcome for each, in the same order.
///
/// Numbers which become part of a text get the decimal separator of the user, as in Excel.
pub(super) fn compute(sheet: &Sheet, inputs: &[CellValue], formulas: &[FormulaCell], decimal_separator: char) -> Result<Vec<Outcome>, String> {
    let mut model = Model::new_empty("table", "en", "UTC", "en")?;
    model.add_sheet(INPUT_SHEET)?;

    for (index, value) in inputs.iter().enumerate() {
        write_value(&mut model, INPUT_SHEET_INDEX, index as i32 + 1, 1, value)?;
    }

    for (position, value) in sheet.cells() {
        write_value(&mut model, TABLE_SHEET_INDEX, position.row as i32, position.column as i32, value)?;
    }

    let mut preparation = Preparation::new(sheet, decimal_separator);
    for cell in formulas {
        let formula = preparation.prepare_formula(&cell.formula.node, cell.position);
        model.update_cell_with_formula(TABLE_SHEET_INDEX, cell.position.row as i32, cell.position.column as i32, format!("={formula}"))?;
    }

    model.evaluate();

    let table = model.workbook.worksheet(TABLE_SHEET_INDEX)?;
    formulas
        .iter()
        .map(|cell| {
            let content = table.cell(cell.position.row as i32, cell.position.column as i32);
            match content.as_deref() {
                Some(Cell::CellFormula { v, .. }) => outcome_of(v),
                Some(Cell::ArrayFormula { r: (1, 1), v, .. }) => outcome_of(v),
                Some(Cell::ArrayFormula { .. }) => Ok(Outcome::SeveralCells),
                _ => Err(format!("The formula of row {} and column {} got lost.", cell.position.row, cell.position.column)),
            }
        })
        .collect()
}

fn write_value(model: &mut Model, sheet: u32, row: i32, column: i32, value: &CellValue) -> Result<(), String> {
    match value {
        CellValue::Number(number) => model.update_cell_with_number(sheet, row, column, *number),
        CellValue::Text(text) => model.update_cell_with_text(sheet, row, column, text),
        CellValue::Boolean(boolean) => model.update_cell_with_bool(sheet, row, column, *boolean),
        CellValue::Empty | CellValue::Formula(_) => Ok(()),
    }
}

fn outcome_of(value: &FormulaValue) -> Result<Outcome, String> {
    match value {
        FormulaValue::Number(number) if number.is_finite() => Ok(Outcome::Value(CellValue::Number(*number))),
        FormulaValue::Number(_) => Ok(Outcome::Error("#NUM!".to_string())),
        FormulaValue::Text(text) => Ok(Outcome::Value(CellValue::Text(text.clone()))),
        FormulaValue::Boolean(boolean) => Ok(Outcome::Value(CellValue::Boolean(*boolean))),
        FormulaValue::Error { ei: Error::SPILL, .. } => Ok(Outcome::SeveralCells),
        FormulaValue::Error { ei, .. } => Ok(Outcome::Error(ei.to_string())),
        FormulaValue::Unevaluated => Err("A formula was not computed.".to_string()),
    }
}

/// Turns a formula into the one which the library has to compute.
///
/// The file keeps the formula as the model wrote it. The library, however, needs help to come to the
/// same result as Excel:
///
/// - The names of input values become references to the cells which hold them.
/// - `TODAY` and `NOW` become a number, which is the same for all formulas and in the time zone of
///   the user.
/// - A number which becomes a text is rounded to 15 digits, as Excel does. Otherwise, `=A2*3&" €"`
///   could result in "3.3000000000000003 €".
/// - An argument beyond the limit of a function results in an error, see [`ArgumentLimit`].
struct Preparation<'a> {
    sheet: &'a Sheet,
    decimal_separator: char,
    now: f64,
    parser: Parser<'static>,

    /// How many variables were used so far. Each one gets a name of its own.
    variable_count: usize,
}

impl<'a> Preparation<'a> {
    fn new(sheet: &'a Sheet, decimal_separator: char) -> Self {
        Self {
            sheet,
            decimal_separator,
            now: serial_number_of_now(),
            parser: new_parser_english(vec![TABLE_SHEET.to_string(), INPUT_SHEET.to_string()], Vec::new(), HashMap::new()),
            variable_count: 0,
        }
    }

    fn prepare_formula(&mut self, node: &Node, cell: Position) -> String {
        let mut node = node.clone();
        self.prepare(&mut node, cell, self.decimal_separator, false);
        to_english_string(&node, &context_of(cell))
    }

    fn prepare(&mut self, node: &mut Node, cell: Position, decimal_separator: char, in_array: bool) {
        match node {
            Node::DefinedNameKind((alias, ..)) => {
                if let Some(index) = input_of_alias(alias) {
                    *node = Node::ReferenceKind {
                        sheet_name: Some(INPUT_SHEET.to_string()),
                        sheet_index: INPUT_SHEET_INDEX,
                        absolute_row: true,
                        absolute_column: true,
                        row: index as i32 + 1,
                        column: 1,
                    };
                }
            },

            Node::OpConcatenateKind { left, right } => {
                for operand in [left, right] {
                    self.prepare(operand, cell, decimal_separator, in_array);
                    self.write_number_as_text(operand, cell, decimal_separator, in_array);
                }
            },

            Node::OpSumKind { left, right, .. }
            | Node::OpProductKind { left, right, .. }
            | Node::OpPowerKind { left, right }
            | Node::CompareKind { left, right, .. } => {
                self.prepare(left, cell, decimal_separator, in_array);
                self.prepare(right, cell, decimal_separator, in_array);
            },

            Node::UnaryKind { right, .. } => self.prepare(right, cell, decimal_separator, in_array),

            Node::FunctionKind { kind, args } => {
                let Some(function) = functions::find(&kind.to_localized_name(get_default_language())) else {
                    return;
                };

                match function.name {
                    "TODAY" => {
                        *node = Node::NumberKind(self.now.floor());
                        return;
                    },
                    "NOW" => {
                        *node = Node::NumberKind(self.now);
                        return;
                    },
                    _ => {},
                }

                for (index, argument) in args.iter_mut().enumerate() {
                    let kind = function.argument(index).unwrap_or(Argument::Value);
                    let in_array = kind == Argument::Array || (in_array && function.takes_arrays);

                    // The library reads a condition such as ">1.5" in English:
                    let separator = if kind == Argument::Criterion { '.' } else { decimal_separator };
                    self.prepare(argument, cell, separator, in_array);
                    if matches!(kind, Argument::Text | Argument::TextCells) {
                        self.write_number_as_text(argument, cell, separator, in_array);
                    }

                    if let ArgumentLimit::Argument { index: limited, maximum } = function.limit && limited == index {
                        self.wrap(argument, cell, |name| format!("IF(ABS({name})>{maximum},{TOO_LARGE},{name})"));
                    }
                }

                if let ArgumentLimit::Difference { maximum } = function.limit {
                    self.limit_difference(node, cell, maximum);
                }
            },

            _ => {},
        }
    }

    /// Writes a number as the text which Excel would write. Anything else stays as it is.
    fn write_number_as_text(&mut self, node: &mut Node, cell: Position, decimal_separator: char, in_array: bool) {
        // Within an expression over ranges, and for a range itself, `find_decimals_in_joined_text` checks the numbers.
        if in_array || matches!(node, Node::RangeKind { .. } | Node::EmptyArgKind) || self.is_text(node, cell) {
            return;
        }

        self.wrap(node, cell, |name| {
            format!(r#"IF(ISNUMBER({name}),IF({name}=0,"0",SUBSTITUTE(ROUND({name},14-INT(LOG10(ABS({name}))))&"",".","{decimal_separator}")),{name})"#)
        });
    }

    /// Whether a part of a formula is a text for sure.
    fn is_text(&self, node: &Node, cell: Position) -> bool {
        match node {
            Node::StringKind(_) | Node::OpConcatenateKind { .. } => true,
            Node::ReferenceKind { sheet_name: None, .. } => {
                area_of(self.sheet, cell, node).is_ok_and(|area| matches!(self.sheet.cell(area.first), CellValue::Text(_)))
            },
            Node::FunctionKind { kind, .. } => functions::find(&kind.to_localized_name(get_default_language())).is_some_and(|function| {
                matches!(function.result_text, ResultText::AllArguments | ResultText::Joined | ResultText::Substituted | ResultText::ChangedCase)
                    || matches!(function.name, "LEFT" | "MID" | "RIGHT" | "TRIM" | "CHAR" | "UNICHAR")
            }),
            _ => false,
        }
    }

    /// Replaces a part of a formula by an expression over it. The expression gets the name of a variable
    /// for it, so that the part is computed only once.
    fn wrap(&mut self, node: &mut Node, cell: Position, expression: impl FnOnce(&str) -> String) {
        self.variable_count += 1;
        let name = format!("part_{}_", self.variable_count);
        let mut wrapped = self.parser.parse(&format!("LET({name},0,{})", expression(&name)), &context_of(cell));
        if let Node::FunctionKind { args, .. } = &mut wrapped && let Some(value) = args.get_mut(1) {
            *value = std::mem::replace(node, Node::EmptyArgKind);
            *node = wrapped;
        }
    }

    /// Lets a function run only when its first two arguments are close enough together. They get
    /// variables as well, so that both are computed only once.
    fn limit_difference(&mut self, node: &mut Node, cell: Position, maximum: u32) {
        self.variable_count += 2;
        let first = format!("part_{}_", self.variable_count - 1);
        let second = format!("part_{}_", self.variable_count);
        let guard = format!("LET({first},0,{second},0,IF(ABS({second}-{first})>{maximum},{TOO_LARGE},0))");
        let mut guard = self.parser.parse(&guard, &context_of(cell));

        if let Node::FunctionKind { args, .. } = node
            && let [first_date, second_date, ..] = args.as_mut_slice()
            && let Node::FunctionKind { args: guard_parts, .. } = &mut guard
            && let [_, first_value, _, second_value, Node::FunctionKind { args: choice, .. }] = guard_parts.as_mut_slice()
            && let [_, _, result] = choice.as_mut_slice()
        {
            *first_value = std::mem::replace(first_date, Node::NamedVariableKind { name: first, id: None });
            *second_value = std::mem::replace(second_date, Node::NamedVariableKind { name: second, id: None });
            *result = std::mem::replace(node, Node::EmptyArgKind);
            *node = guard;
        }
    }
}

/// The current date and time of the user as Excel counts them, in days.
fn serial_number_of_now() -> f64 {
    let now = Local::now().naive_local();
    let days = (now.date() - FIRST_DAY).num_days() as f64;
    days + f64::from(now.num_seconds_from_midnight()) / 86_400.0
}