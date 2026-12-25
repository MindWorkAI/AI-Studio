//! The table whose formulas are computed: its cells, and where they are.

use ironcalc_base::expressions::utils::number_to_column;
use serde::{Deserialize, Serialize};

/// What a cell or an input value holds.
#[derive(Debug, Clone, PartialEq, Deserialize, Serialize)]
#[serde(try_from = "CellContent", into = "CellContent")]
pub enum CellValue {
    Empty,

    /// A number, or a date as the number Excel stores for it.
    Number(f64),
    Text(String),
    Boolean(bool),

    /// A formula in the notation of Excel in English, with its equals sign.
    Formula(String),
}

/// How a cell travels between the app and the runtime: its kind, and the one field which belongs to it.
#[derive(Default, Deserialize, Serialize)]
struct CellContent {
    kind: CellKind,

    #[serde(default, skip_serializing_if = "Option::is_none")]
    number: Option<f64>,

    /// The text, or the formula.
    #[serde(default, skip_serializing_if = "Option::is_none")]
    text: Option<String>,

    #[serde(default, skip_serializing_if = "Option::is_none")]
    boolean: Option<bool>,
}

/// The names stay as they are here, since the app writes the values of every enum in this form.
#[derive(Default, Deserialize, Serialize)]
enum CellKind {
    #[default]
    Empty,
    Number,
    Text,
    Boolean,
    Formula,
}

impl TryFrom<CellContent> for CellValue {
    type Error = &'static str;

    fn try_from(content: CellContent) -> Result<Self, Self::Error> {
        match content.kind {
            CellKind::Empty => Ok(CellValue::Empty),
            CellKind::Number => content.number.map(CellValue::Number).ok_or("a number is missing"),
            CellKind::Text => content.text.map(CellValue::Text).ok_or("a text is missing"),
            CellKind::Boolean => content.boolean.map(CellValue::Boolean).ok_or("a boolean is missing"),
            CellKind::Formula => content.text.map(CellValue::Formula).ok_or("a formula is missing"),
        }
    }
}

impl From<CellValue> for CellContent {
    fn from(value: CellValue) -> Self {
        match value {
            CellValue::Empty => Self::default(),
            CellValue::Number(number) => Self { kind: CellKind::Number, number: Some(number), ..Self::default() },
            CellValue::Text(text) => Self { kind: CellKind::Text, text: Some(text), ..Self::default() },
            CellValue::Boolean(boolean) => Self { kind: CellKind::Boolean, boolean: Some(boolean), ..Self::default() },
            CellValue::Formula(formula) => Self { kind: CellKind::Formula, text: Some(formula), ..Self::default() },
        }
    }
}

/// Where a cell is. Both numbers count from 1, and row 1 holds the headers.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Hash, PartialOrd, Ord, Serialize)]
pub struct Position {
    pub row: usize,
    pub column: usize,
}

/// A rectangle of cells within the table, both corners included.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) struct Area {
    pub(super) first: Position,
    pub(super) last: Position,
}

impl Area {
    pub(super) fn of_cell(cell: Position) -> Self {
        Self { first: cell, last: cell }
    }

    pub(super) fn rows(&self) -> usize {
        self.last.row - self.first.row + 1
    }

    pub(super) fn columns(&self) -> usize {
        self.last.column - self.first.column + 1
    }

    /// Whether the cells form one row or one column.
    pub(super) fn is_line(&self) -> bool {
        self.rows() == 1 || self.columns() == 1
    }

    pub(super) fn has_shape_of(&self, other: &Area) -> bool {
        self.rows() == other.rows() && self.columns() == other.columns()
    }

    pub(super) fn cells(self) -> impl Iterator<Item = Position> {
        (self.first.row..=self.last.row)
            .flat_map(move |row| (self.first.column..=self.last.column).map(move |column| Position { row, column }))
    }
}

/// The table, row by row. Every row has the same number of cells.
pub(super) struct Sheet {
    rows: Vec<Vec<CellValue>>,
    columns: usize,
}

impl Sheet {
    /// Takes over the rows of a request. A row which is shorter than the longest one gets empty cells.
    pub(super) fn new(mut rows: Vec<Vec<CellValue>>) -> Self {
        let columns = rows.iter().map(Vec::len).max().unwrap_or(0);
        for row in &mut rows {
            row.resize(columns, CellValue::Empty);
        }

        Self { rows, columns }
    }

    pub(super) fn row_count(&self) -> usize {
        self.rows.len()
    }

    pub(super) fn column_count(&self) -> usize {
        self.columns
    }

    pub(super) fn cell(&self, position: Position) -> &CellValue {
        &self.rows[position.row - 1][position.column - 1]
    }

    pub(super) fn cells(&self) -> impl Iterator<Item = (Position, &CellValue)> {
        self.rows.iter().enumerate().flat_map(|(row, cells)| {
            cells
                .iter()
                .enumerate()
                .map(move |(column, value)| (Position { row: row + 1, column: column + 1 }, value))
        })
    }
}

/// The name of a cell or a range as Excel writes it, e.g., `B7` or `B2:B7`.
pub(super) fn describe_area(first: (i32, i32), last: (i32, i32)) -> String {
    let describe = |(row, column): (i32, i32)| format!("{}{row}", number_to_column(column).unwrap_or_default());
    if first == last {
        describe(first)
    } else {
        format!("{}:{}", describe(first), describe(last))
    }
}