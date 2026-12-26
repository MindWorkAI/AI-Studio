//! The formulas of the rows which the app receives of a workbook, when it asks for them, see
//! `ExtractDataQuery::with_formulas`.
//!
//! The rows of a workbook hold the results of its formulas and never the formulas themselves, no matter
//! what the app asks for. The formulas come behind the rows, in a chunk of their own, see
//! `Metadata::Formulas`:
//!
//! - The reader of workbooks puts the formulas of a row next to its text, see `RowFormulas`. So they
//!   travel together, and the app receives the formulas of exactly those rows it receives.
//! - `CharacterBudget` takes them out again and counts them against the characters the app takes.
//! - `FormulaCollector` gathers them: a formula which was copied downwards becomes a single entry.
//! - `filtered_events` passes them through the prompt-injection filter at the end, see
//!   `FormulaCollector::into_filtered`.

mod notation;

use std::collections::{BTreeSet, HashMap};
use std::sync::{Arc, LazyLock};
use crate::prompt_injection::{Report, sanitize_text, sanitize_text_as, Sanitizer, TextKind};
use regex::Regex;
use serde::Serialize;

use notation::{folded_name, letters_of, possible_names_in};
pub(super) use notation::{CellPosition, shifted, without_stored_prefixes};

/// How many characters an entry of a formula takes for the app besides the formula itself, for its
/// cells and the form the app puts it into.
const CHARACTERS_AROUND_A_FORMULA: usize = 40;

/// The same for an entry of a name.
const CHARACTERS_AROUND_A_NAME: usize = 25;

/// Where a formula joins two texts, as in `"Total "&"costs"`.
static JOINED_TEXTS: LazyLock<Regex> = LazyLock::new(|| Regex::new(r#""\s*&\s*""#).expect("the pattern of joined texts must be valid"));

/// The formula of a cell, as Excel shows it but without the equals sign in front.
#[derive(Clone, Debug, PartialEq)]
pub(super) struct CellFormula {
    pub(super) position: CellPosition,
    pub(super) text: String,
}

/// What the formulas of a sheet have in common.
#[derive(Debug)]
pub(super) struct FormulaSource {
    /// The first column of the sheet with content, counted from 0. The rows start at it.
    pub(super) first_column: u32,

    pub(super) names: Arc<DefinedNames>,
}

/// The formulas of a row of a sheet, next to its text, see `Chunk::formulas`.
///
/// The first row of a sheet carries those in front of it as well, and the last row those behind it:
/// the file may hold no result for a formula, and a cell without one makes no row.
#[derive(Clone, Debug)]
pub(super) struct RowFormulas {
    pub(super) source: Arc<FormulaSource>,
    pub(super) cells: Vec<CellFormula>,

    /// Whether the row holds formulas which cannot be shown, see `SheetFormulas::has_hidden`.
    pub(super) has_hidden: bool,
}

/// The names a workbook defines for cells, values, or formulas.
#[derive(Debug, Default)]
pub(super) struct DefinedNames {
    names: Vec<DefinedName>,

    /// Where each name stands in `names`. Several sheets may each define the same name for themselves.
    by_folded_name: HashMap<String, Vec<usize>>,
}

/// A name a workbook defines.
#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct DefinedName {
    name: String,

    /// What the name stands for: cells such as `Data!$B$2`, a value, or a formula.
    target: String,
}

impl DefinedNames {
    /// The names as calamine reads them, each with its target.
    pub(super) fn of(names: &[(String, String)]) -> Self {
        let names: Vec<DefinedName> = names.iter()
            .map(|(name, target)| DefinedName { name: name.clone(), target: without_stored_prefixes(target) })
            .collect();

        let mut by_folded_name: HashMap<String, Vec<usize>> = HashMap::new();
        for (index, defined) in names.iter().enumerate() {
            by_folded_name.entry(folded_name(&defined.name)).or_default().push(index);
        }

        Self { names, by_folded_name }
    }

    /// The names a formula uses, and those which their targets use in turn, by their index and without
    /// the known ones.
    fn used_by(&self, formula: &str, is_known: impl Fn(usize) -> bool) -> BTreeSet<usize> {
        let mut used = BTreeSet::new();
        if self.names.is_empty() {
            return used;
        }

        let mut formulas = vec![formula];
        while let Some(formula) = formulas.pop() {
            for word in possible_names_in(formula) {
                for &index in self.by_folded_name.get(&folded_name(word)).into_iter().flatten() {
                    if !is_known(index) && used.insert(index) {
                        formulas.push(&self.names[index].target);
                    }
                }
            }
        }

        used
    }

    /// How many characters names take for the app.
    fn cost_of(&self, names: &BTreeSet<usize>) -> usize {
        names.iter()
            .map(|&index| &self.names[index])
            .map(|defined| length_of(&defined.name) + length_of(&defined.target) + CHARACTERS_AROUND_A_NAME)
            .sum()
    }
}

/// The formulas of a sheet, as far as the app receives its rows, see `Metadata::Formulas`.
#[derive(Clone, Debug, Serialize)]
pub struct SheetFormulas {
    /// The name of the sheet, as the facts give it.
    sheet_name: String,

    /// The letters of the column in which the rows of the sheet start, since the rows name none.
    first_column: String,

    formulas: Vec<FormulaEntry>,

    /// Whether the rows hold formulas which are not shown: those of a format other than XLSX, or one
    /// which could not be read.
    has_hidden: bool,

    /// The row whose formulas are not all here, since they take more than all the app takes. The text
    /// of the row arrived, and the rows behind it come with the next part.
    incomplete_row: Option<usize>,
}

/// A formula, and the cells of a column which hold it.
#[derive(Clone, Debug, PartialEq, Serialize)]
pub struct FormulaEntry {
    /// The letters of the column.
    column: String,

    first_row: usize,
    last_row: usize,

    /// The formula of the first cell. The cells below it hold the same one, copied downwards.
    formula: String,
}

/// The formulas the app receives, once they passed the prompt-injection filter.
pub(super) struct FilteredFormulas {
    pub(super) sheets: Vec<SheetFormulas>,
    pub(super) names: Vec<DefinedName>,
    pub(super) report: Report,
}

/// Gathers the formulas of the rows which the app receives, in the order of the rows.
#[derive(Default)]
pub(super) struct FormulaCollector {
    sheets: Vec<CollectedSheet>,

    /// The names the formulas use, by their index in `DefinedNames`.
    used_names: BTreeSet<usize>,
}

struct CollectedSheet {
    sheet_name: String,
    source: Arc<FormulaSource>,
    entries: Vec<CollectedFormula>,

    /// The last entry of each column, which the next row may continue.
    last_entries: HashMap<u32, usize>,

    has_hidden: bool,
    incomplete_row: Option<usize>,
}

/// A formula, and the last row down to which it was copied.
struct CollectedFormula {
    first: CellFormula,
    last_row: u32,
}

impl CollectedSheet {
    /// The entry a formula continues, since it is the one of the cell above, copied downwards.
    fn entry_continued_by(&self, cell: &CellFormula) -> Option<usize> {
        let index = *self.last_entries.get(&cell.position.column)?;
        let entry = &self.entries[index];
        let is_copy = entry.last_row + 1 == cell.position.row
            && shifted(&entry.first.text, entry.first.position, cell.position).as_deref() == Some(cell.text.as_str());

        is_copy.then_some(index)
    }

    fn is_empty(&self) -> bool {
        self.entries.is_empty() && !self.has_hidden && self.incomplete_row.is_none()
    }
}

impl FormulaCollector {
    /// Takes the formulas of a row, unless they cost more than `room`. Returns what they cost, or
    /// `None` when they do not fit, and then takes none of them. The characters are counted in UTF-16
    /// code units, as .NET counts.
    pub(super) fn take(&mut self, sheet_name: &str, row: RowFormulas, room: usize) -> Option<usize> {
        let sheet = self.sheet_of(sheet_name, &row.source);
        let mut names_of_row = BTreeSet::new();
        let mut cost = 0;
        for cell in row.cells.iter().filter(|cell| self.sheets[sheet].entry_continued_by(cell).is_none()) {
            cost += cost_of(cell);
            names_of_row.extend(row.source.names.used_by(&cell.text, |name| self.used_names.contains(&name) || names_of_row.contains(&name)));
        }

        if cost + row.source.names.cost_of(&names_of_row) > room {
            return None;
        }

        Some(self.take_cells(sheet, row, usize::MAX).0)
    }

    /// Takes the formulas of a row up to the first one which does not fit into `room` anymore, and notes
    /// that the row is incomplete then. Returns what those taken cost.
    pub(super) fn take_what_fits(&mut self, sheet_name: &str, row_number: usize, row: RowFormulas, room: usize) -> usize {
        let sheet = self.sheet_of(sheet_name, &row.source);
        let (cost, is_complete) = self.take_cells(sheet, row, room);
        if !is_complete {
            self.sheets[sheet].incomplete_row.get_or_insert(row_number);
        }

        cost
    }

    /// The index of a sheet in `sheets`. The rows of a sheet follow each other.
    fn sheet_of(&mut self, sheet_name: &str, source: &Arc<FormulaSource>) -> usize {
        if self.sheets.last().is_none_or(|sheet| !Arc::ptr_eq(&sheet.source, source)) {
            self.sheets.push(CollectedSheet {
                sheet_name: sheet_name.to_string(),
                source: source.clone(),
                entries: Vec::new(),
                last_entries: HashMap::new(),
                has_hidden: false,
                incomplete_row: None,
            });
        }

        self.sheets.len() - 1
    }

    /// Takes the formulas of a row as far as they fit. Returns what they cost, and whether all fit.
    fn take_cells(&mut self, sheet: usize, row: RowFormulas, room: usize) -> (usize, bool) {
        let sheet = &mut self.sheets[sheet];
        sheet.has_hidden |= row.has_hidden;

        let mut spent = 0;
        for cell in row.cells {
            if let Some(index) = sheet.entry_continued_by(&cell) {
                sheet.entries[index].last_row = cell.position.row;
                continue;
            }

            let names = row.source.names.used_by(&cell.text, |name| self.used_names.contains(&name));
            let cost = cost_of(&cell) + row.source.names.cost_of(&names);
            if cost > room - spent {
                return (spent, false);
            }

            spent += cost;
            self.used_names.extend(names);
            sheet.last_entries.insert(cell.position.column, sheet.entries.len());
            sheet.entries.push(CollectedFormula { last_row: cell.position.row, first: cell });
        }

        (spent, true)
    }

    /// The formulas gathered, after the prompt-injection filter, or `None` when there are none and none
    /// is missing either.
    ///
    /// Anybody can put a text into a formula, or name a cell as they like. The filter reads the
    /// formulas and what the names stand for as content, one after another, and the names as names. The
    /// joined parts of a text, as in `"Total "&"costs"`, are read together as well. Scanning is CPU
    /// work, so call this off the async worker.
    pub(super) fn into_filtered(self) -> Option<FilteredFormulas> {
        let sheets: Vec<CollectedSheet> = self.sheets.into_iter().filter(|sheet| !sheet.is_empty()).collect();
        let defined_names = sheets.first()?.source.names.clone();
        let names: Vec<&DefinedName> = self.used_names.iter().map(|&index| &defined_names.names[index]).collect();

        let mut sanitizer = Sanitizer::new();
        let mut released = Vec::new();
        let texts = sheets.iter().flat_map(|sheet| &sheet.entries).map(|entry| format!("={}", entry.first.text))
            .chain(names.iter().map(|defined| defined.target.clone()));

        for (id, text) in (0..).zip(texts) {
            released.extend(match filtered_across_joined_texts(&text) {
                Some((filtered, report)) => {
                    sanitizer.absorb(report);
                    sanitizer.push(id, &filtered)
                },

                None => sanitizer.push(id, &text),
            });
        }

        released.extend(sanitizer.flush());
        let mut texts = released.into_iter().map(|(_, text)| text);
        let sheets = sheets.into_iter()
            .map(|sheet| SheetFormulas {
                sheet_name: sheet.sheet_name,
                first_column: letters_of(sheet.source.first_column),
                formulas: sheet.entries.iter().zip(texts.by_ref())
                    .map(|(entry, formula)| FormulaEntry {
                        column: letters_of(entry.first.position.column),
                        first_row: entry.first.position.row as usize + 1,
                        last_row: entry.last_row as usize + 1,
                        formula,
                    })
                    .collect(),
                has_hidden: sheet.has_hidden,
                incomplete_row: sheet.incomplete_row,
            })
            .collect();

        let names = names.into_iter().zip(texts)
            .map(|(defined, target)| {
                let (name, report) = sanitize_text_as(&defined.name, TextKind::Names);
                sanitizer.absorb(report);
                DefinedName { name, target }
            })
            .collect();

        Some(FilteredFormulas { sheets, names, report: sanitizer.into_report() })
    }
}

/// How many characters an entry of a formula takes for the app.
fn cost_of(cell: &CellFormula) -> usize {
    length_of(&cell.text) + CHARACTERS_AROUND_A_FORMULA
}

fn length_of(text: &str) -> usize {
    text.encode_utf16().count()
}

/// What the filter leaves of a formula when it reads the joined parts of its texts together, or `None`
/// when it finds nothing there.
fn filtered_across_joined_texts(formula: &str) -> Option<(String, Report)> {
    if !JOINED_TEXTS.is_match(formula) {
        return None;
    }

    let (filtered, report) = sanitize_text(&JOINED_TEXTS.replace_all(formula, ""));
    (!report.is_empty()).then_some((filtered, report))
}

#[cfg(test)]
mod tests {
    use super::*;

    /// A sheet whose workbook defines the given names, each with its target.
    fn sheet_with(names: &[(&str, &str)]) -> Arc<FormulaSource> {
        let names: Vec<(String, String)> = names.iter().map(|(name, target)| (name.to_string(), target.to_string())).collect();
        Arc::new(FormulaSource { first_column: 0, names: Arc::new(DefinedNames::of(&names)) })
    }

    /// A row with a formula in each of the given columns, both counted from 0.
    fn row_of(source: &Arc<FormulaSource>, row: u32, formulas: &[(u32, &str)]) -> RowFormulas {
        RowFormulas {
            source: source.clone(),
            cells: formulas.iter().map(|(column, text)| CellFormula { position: CellPosition { row, column: *column }, text: text.to_string() }).collect(),
            has_hidden: false,
        }
    }

    /// The entries of the only sheet, each as its cells and its formula, and the names.
    fn entries_of(collector: FormulaCollector) -> (Vec<String>, Vec<String>) {
        let filtered = collector.into_filtered().expect("there must be formulas");
        assert_eq!(filtered.sheets.len(), 1);
        assert!(filtered.report.is_empty());

        let entries = filtered.sheets[0].formulas.iter().map(|entry| format!("{}{}:{} {}", entry.column, entry.first_row, entry.last_row, entry.formula)).collect();
        let names = filtered.names.iter().map(|defined| format!("{} -> {}", defined.name, defined.target)).collect();
        (entries, names)
    }

    /// Only a formula which was copied from the cell right above continues an entry. One which reads the
    /// same but was not copied is another formula, since a fixed row would have stayed.
    #[test]
    fn a_formula_copied_downwards_is_one_entry() {
        let source = sheet_with(&[]);
        let mut collector = FormulaCollector::default();
        for (row, formulas) in [
            (1, [(2, "A2*B$1"), (3, "SUM($A$2:A2)")]),
            (2, [(2, "A3*B$1"), (3, "SUM($A$2:A3)")]),
            (3, [(2, "A4*B$1"), (3, "SUM($A$2:A3)")]),
            (5, [(2, "A6*B$1"), (3, "SUM($A$2:A4)")]),
        ] {
            assert!(collector.take("Plan", row_of(&source, row, &formulas), usize::MAX).is_some());
        }

        assert_eq!(entries_of(collector).0, vec!["C2:4 =A2*B$1", "D2:3 =SUM($A$2:A2)", "D4:4 =SUM($A$2:A3)", "C6:6 =A6*B$1", "D6:6 =SUM($A$2:A4)"]);
    }

    /// The names a formula uses come along, and those which their targets use. A name counts once, no
    /// matter how often it is used, and Excel ignores its case.
    #[test]
    fn the_names_behind_the_formulas_come_along() {
        let source = sheet_with(&[
            ("Unbenutzt", "Eingaben!$B$9"),
            ("Größe", "Eingaben!$B$1"),
            ("Monatszins", "_xlfn.ROUND(Zinssatz/12,4)"),
            ("Zinssatz", "Eingaben!$B$2"),
            ("Satz", "'Q1'!$A$1"),
            ("Satz", "'Q2'!$A$1"),
        ]);

        let mut collector = FormulaCollector::default();
        let first = collector.take("Plan", row_of(&source, 0, &[(1, "A1*GRÖSSE+A1*größe"), (2, "A1*Monatszins")]), usize::MAX).expect("the formulas must fit");
        let again = collector.take("Plan", row_of(&source, 1, &[(1, "A1*größe"), (2, "Satz")]), usize::MAX).expect("the formulas must fit");
        assert!(first > again);
        assert_eq!(entries_of(collector).1, vec![
            "Größe -> Eingaben!$B$1",
            "Monatszins -> ROUND(Zinssatz/12,4)",
            "Zinssatz -> Eingaben!$B$2",
            "Satz -> 'Q1'!$A$1",
            "Satz -> 'Q2'!$A$1",
        ]);
    }

    /// A row which does not fit leaves nothing behind, and a copied formula costs nothing.
    #[test]
    fn formulas_are_taken_only_as_far_as_they_fit() {
        let source = sheet_with(&[("Zinssatz", "Eingaben!$B$2")]);
        let mut collector = FormulaCollector::default();
        let row = |index: u32| row_of(&source, index, &[(1, "Zinssatz"), (2, "1+1")]);

        let cost = 8 + 3 + 2 * CHARACTERS_AROUND_A_FORMULA + 8 + 13 + CHARACTERS_AROUND_A_NAME;
        assert_eq!(collector.take("Plan", row(0), cost - 1), None);
        assert_eq!(collector.take("Plan", row(0), cost), Some(cost));
        assert_eq!(collector.take("Plan", row(1), 0), Some(0));
        assert_eq!(collector.take_what_fits("Plan", 9, row(8), 8 + CHARACTERS_AROUND_A_FORMULA), 8 + CHARACTERS_AROUND_A_FORMULA);

        let filtered = collector.into_filtered().expect("there must be formulas");
        assert_eq!(filtered.sheets[0].incomplete_row, Some(9));
        assert_eq!(filtered.sheets[0].formulas.len(), 3);
        assert!(FormulaCollector::default().into_filtered().is_none());
    }
}