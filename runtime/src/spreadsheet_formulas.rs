//! Checks and computes the formulas of a table before the app writes them into an Excel file.
//!
//! A model writes the formulas, and it never computes itself: AI Studio computes them here and stores
//! each formula together with its result. Programs which read a file without computing, such as our own
//! reader, then find the results as well. Excel computes everything anew when it opens the file.
//!
//! Because a model writes them, the formulas are untrusted. `functions.rs` lists what they may use,
//! `formula.rs` checks what they do, and `effort.rs` how much they take, all before anything is computed.

mod computation;
mod dependencies;
mod effort;
mod formula;
mod functions;
mod issue;
mod names;
mod sheet;

#[cfg(test)]
mod tests;

use std::collections::{HashMap, HashSet};
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::thread;

use axum::Json;
use log::error;
use serde::{Deserialize, Serialize};

use computation::Outcome;
use dependencies::{FormulaCell, FormulaGrid};
use effort::{MAX_EFFORT, TextLengths, effort_of, effort_of_reading};
use formula::FormulaChecker;
use issue::{Finding, FormulaIssue, FormulaIssueCode};
use sheet::{CellValue, Position, Sheet};

/// The most characters a cell of Excel can hold.
const MAX_CELL_CHARACTERS: usize = 32_767;

/// The stack of the thread which computes. The library calls itself for every part of a formula, and a
/// formula of 8,192 characters may consist of as many parts. The memory is reserved, not used.
const STACK_BYTES: usize = 256 * 1024 * 1024;

/// A whole number above this has more digits than Excel writes.
const MAX_WHOLE_NUMBER: f64 = 1e15;

/// A table with formulas, and the input values these use.
#[derive(Deserialize)]
pub struct ComputeFormulasRequest {
    /// The cells row by row. The first row holds the headers.
    pub rows: Vec<Vec<CellValue>>,

    /// The values on the sheet of their own, which formulas use by their names.
    #[serde(default)]
    pub inputs: Vec<InputValue>,

    /// Whether the user writes numbers with a decimal comma. It matters for numbers within texts.
    #[serde(default)]
    pub uses_decimal_comma: bool,
}

/// A value the user can change in the file, and the name formulas use for it.
#[derive(Deserialize)]
pub struct InputValue {
    pub name: String,
    pub value: CellValue,
}

/// The results of all formulas, or everything which keeps them from being computed.
#[derive(Debug, Default, Serialize)]
pub struct ComputeFormulasResponse {
    /// Whether the check and the computation worked. There may be issues all the same.
    pub success: bool,

    /// Why the computation failed, for the log.
    pub message: String,

    /// What is wrong with the formulas or the names. With any issue, there are no results.
    pub issues: Vec<FormulaIssue>,

    /// One result for each formula, row by row.
    pub results: Vec<FormulaResult>,

    /// The names of the input values as the formulas in the file use them, in the order of the request.
    pub input_names: Vec<String>,
}

impl ComputeFormulasResponse {
    fn failure(message: impl Into<String>) -> Self {
        Self { message: message.into(), ..Self::default() }
    }

    fn with_issues(issues: Vec<FormulaIssue>) -> Self {
        Self { success: true, issues, ..Self::default() }
    }
}

/// A formula which was computed.
#[derive(Debug, Serialize)]
pub struct FormulaResult {
    pub cell: Position,

    /// The formula in the notation of the file, without an equals sign.
    pub formula: String,
    pub value: CellValue,
}

/// Checks and computes the formulas of a table.
///
/// The work runs on a thread of its own because of the stack it needs, and on the blocking pool because
/// it can take seconds.
pub async fn compute_formulas(Json(request): Json<ComputeFormulasRequest>) -> Json<ComputeFormulasResponse> {
    let work = tokio::task::spawn_blocking(move || {
        thread::Builder::new()
            .name("spreadsheet-formulas".to_string())
            .stack_size(STACK_BYTES)
            .spawn(move || catch_unwind(AssertUnwindSafe(|| compute(request))))
            .map_err(|error| format!("The thread could not be started: {error}"))?
            .join()
            .and_then(|result| result)
            .map_err(|panic| {
                let message = panic
                    .downcast_ref::<&str>()
                    .map(|message| message.to_string())
                    .or_else(|| panic.downcast_ref::<String>().cloned())
                    .unwrap_or_else(|| "no message".to_string());

                format!("The computation panicked: {message}")
            })?
    });

    let result = work.await.unwrap_or_else(|error| Err(format!("The computation was aborted: {error}")));
    Json(result.unwrap_or_else(|message| {
        error!(Source = "Spreadsheet Formulas"; "Could not compute the formulas of a table: {message}");
        ComputeFormulasResponse::failure(message)
    }))
}

fn compute(request: ComputeFormulasRequest) -> Result<ComputeFormulasResponse, String> {
    let sheet = Sheet::new(request.rows);
    let input_names = match names::check_names(request.inputs.iter().map(|input| input.name.as_str())) {
        Ok(input_names) => input_names,
        Err(findings) => return Ok(ComputeFormulasResponse::with_issues(findings.into_iter().map(Finding::without_cell).collect())),
    };

    let input_values: Vec<CellValue> = request.inputs.into_iter().map(|input| input.value).collect();
    if input_values.iter().any(|value| matches!(value, CellValue::Formula(_))) {
        return Err("An input value is a formula.".to_string());
    }

    let too_much_work = || Ok(ComputeFormulasResponse::with_issues(vec![Finding::new(FormulaIssueCode::TooMuchWork, "").without_cell()]));
    if effort_of_reading(&sheet) > MAX_EFFORT {
        return too_much_work();
    }

    let mut checker = FormulaChecker::new(&sheet, &input_names);
    let mut formulas = Vec::new();
    let mut issues = Vec::new();
    for (position, value) in sheet.cells() {
        let CellValue::Formula(text) = value else {
            continue;
        };

        match checker.check(text, position) {
            Ok(formula) => formulas.push(FormulaCell { position, formula }),
            Err(finding) => issues.push(finding.in_cell(position)),
        }
    }

    if !issues.is_empty() {
        return Ok(ComputeFormulasResponse::with_issues(issues));
    }

    // Going through the dependencies takes as long as reading their cells, so this comes first:
    if effort_of(&sheet, &formulas, None) > MAX_EFFORT {
        return too_much_work();
    }

    let grid = FormulaGrid::new(&formulas, sheet.column_count());
    let order = match grid.order() {
        Ok(order) => order,
        Err(circles) => return Ok(ComputeFormulasResponse::with_issues(circles)),
    };

    let lengths = match TextLengths::estimate(&sheet, &input_values, &formulas, &order) {
        Ok(lengths) => lengths,
        Err(issue) => return Ok(ComputeFormulasResponse::with_issues(vec![issue])),
    };

    if effort_of(&sheet, &formulas, Some(&lengths)) > MAX_EFFORT {
        return too_much_work();
    }

    let decimal_separator = if request.uses_decimal_comma { ',' } else { '.' };
    let outcomes = computation::compute(&sheet, &input_values, &formulas, decimal_separator)?;

    let issues = find_issues_of_results(&sheet, &grid, &formulas, &outcomes);
    if !issues.is_empty() {
        return Ok(ComputeFormulasResponse::with_issues(issues));
    }

    let results = formulas
        .into_iter()
        .zip(outcomes)
        .filter_map(|(cell, outcome)| match outcome {
            Outcome::Value(value) => Some(FormulaResult { cell: cell.position, formula: cell.formula.file_text, value }),
            Outcome::Error(_) | Outcome::SeveralCells => None,
        })
        .collect();

    Ok(ComputeFormulasResponse { success: true, results, input_names, ..ComputeFormulasResponse::default() })
}

/// Finds the results which cannot go into the file.
///
/// An error travels through every formula which reads it, so only the formulas in which one begins
/// are named.
fn find_issues_of_results(sheet: &Sheet, grid: &FormulaGrid, formulas: &[FormulaCell], outcomes: &[Outcome]) -> Vec<FormulaIssue> {
    let failed: HashSet<usize> = (0..outcomes.len()).filter(|index| !matches!(outcomes[*index], Outcome::Value(_))).collect();
    let results: HashMap<Position, &Outcome> = formulas.iter().map(|cell| cell.position).zip(outcomes).collect();
    let number_at = |position: Position| match (sheet.cell(position), results.get(&position)) {
        (CellValue::Number(number), _) | (_, Some(Outcome::Value(CellValue::Number(number)))) => Some(*number),
        _ => None,
    };

    let mut issues = Vec::new();
    for (index, (cell, outcome)) in formulas.iter().zip(outcomes).enumerate() {
        let finding = match outcome {
            _ if failed.contains(&index) && grid.dependencies_of(index).any(|dependency| failed.contains(&dependency)) => continue,
            Outcome::Error(error) => Finding::new(FormulaIssueCode::ResultIsError, error),
            Outcome::SeveralCells => Finding::new(FormulaIssueCode::SeveralCells, ""),
            Outcome::Value(CellValue::Text(text)) if text.encode_utf16().count() > MAX_CELL_CHARACTERS => {
                Finding::new(FormulaIssueCode::ResultTooLong, "")
            },
            Outcome::Value(_) => {
                let has_decimals = |position: &Position| number_at(*position).is_some_and(|number| number.fract() != 0.0 || number.abs() >= MAX_WHOLE_NUMBER);
                match cell.formula.joined_areas.iter().flat_map(|area| area.cells()).find(has_decimals) {
                    Some(position) => Finding::new(FormulaIssueCode::DecimalsInJoinedText, "").with_cells(vec![position]),
                    None => continue,
                }
            },
        };

        issues.push(finding.in_cell(cell.position));
    }

    issues
}