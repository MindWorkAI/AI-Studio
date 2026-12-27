//! Why a formula, or the name of an input value, cannot be used.

use serde::Serialize;

use super::sheet::Position;

/// What is wrong with a formula or an input value.
///
/// The app words the answer for the model, so a code says exactly one thing.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize)]
#[serde(rename_all = "SCREAMING_SNAKE_CASE")]
pub enum FormulaIssueCode {
    /// The name is not one Excel accepts, e.g., because it contains a space or looks like a cell.
    InvalidInputName,

    /// Another input value has the same name; Excel ignores the case.
    DuplicateInputName,

    /// The formula is longer than Excel allows.
    FormulaTooLong,

    /// The formula contains more nested parentheses than Excel allows.
    NestedTooDeeply,

    /// The formula cannot be read, e.g., because it separates arguments by semicolons. When a
    /// parenthesis lacks its counterpart, the subject is that parenthesis.
    SyntaxError,

    /// The formula uses something which AI Studio leaves out on purpose, such as a constant array.
    NotSupported,

    /// The formula calls a function which does not exist or is not on our list.
    FunctionNotAvailable,

    /// A function has too many or too few arguments.
    WrongArgumentCount,

    /// An argument is empty which the function needs.
    ArgumentMissing,

    /// The formula reads another sheet or another file.
    OtherSheet,

    /// The formula reads a cell outside the table.
    OutsideTable,

    /// The formula uses a name which no input value has.
    UnknownName,

    /// There is a range where only one value fits.
    RangeNotAllowed,

    /// There is a value where the function needs a range.
    RangeRequired,

    /// The ranges of a function have to be of the same size, but are not.
    RangesDiffer,

    /// The function needs a range which is one row or one column.
    LineRequired,

    /// The result would fill several cells.
    SeveralCells,

    /// A text within the formula is longer than Excel allows.
    TextTooLong,

    /// A text stands for a number or a date, which each language of Excel reads differently.
    DependsOnLanguage,

    /// The formula depends on its own result.
    CircularReference,

    /// The text which the formula puts together could become far too long.
    TextGrowsTooLarge,

    /// All formulas together would take too long to compute.
    TooMuchWork,

    /// The result is longer than a cell of Excel can hold.
    ResultTooLong,

    /// A function which joins the text of whole ranges reads a number with decimals, whose text we
    /// cannot tell in the way Excel writes it.
    DecimalsInJoinedText,

    /// The result is an error, such as `#DIV/0!`.
    ResultIsError,
}

/// Something which keeps a table from being computed.
#[derive(Debug, Clone, PartialEq, Eq, Serialize)]
pub struct FormulaIssue {
    pub code: FormulaIssueCode,

    /// The cell of the formula, or none for the name of an input value and for the table as a whole.
    pub cell: Option<Position>,

    /// What the issue is about, e.g., the name of a function, a reference, or an error value.
    pub subject: String,

    /// The character of the formula at which it cannot be read, counted from 1, with its equals sign.
    pub character: Option<usize>,

    /// The other cells which are part of the issue, such as those of a circle.
    pub related_cells: Vec<Position>,
}

/// What a check found, before it is known which cell it belongs to.
#[derive(Debug, Clone, PartialEq, Eq)]
pub(super) struct Finding {
    pub(super) code: FormulaIssueCode,
    pub(super) subject: String,
    pub(super) character: Option<usize>,
    pub(super) related_cells: Vec<Position>,
}

impl Finding {
    pub(super) fn new(code: FormulaIssueCode, subject: impl Into<String>) -> Self {
        Self {
            code,
            subject: subject.into(),
            character: None,
            related_cells: Vec::new(),
        }
    }

    pub(super) fn at_character(mut self, character: usize) -> Self {
        self.character = Some(character);
        self
    }

    pub(super) fn map_character(mut self, map: impl FnOnce(usize) -> Option<usize>) -> Self {
        self.character = self.character.and_then(map);
        self
    }

    pub(super) fn with_cells(mut self, cells: Vec<Position>) -> Self {
        self.related_cells = cells;
        self
    }

    pub(super) fn in_cell(self, cell: Position) -> FormulaIssue {
        FormulaIssue {
            code: self.code,
            cell: Some(cell),
            subject: self.subject,
            character: self.character,
            related_cells: self.related_cells,
        }
    }

    pub(super) fn without_cell(self) -> FormulaIssue {
        FormulaIssue {
            code: self.code,
            cell: None,
            subject: self.subject,
            character: self.character,
            related_cells: self.related_cells,
        }
    }
}