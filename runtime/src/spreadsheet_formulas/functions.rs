//! The functions a formula may use, and what each of them takes.
//!
//! The formulas come from a model, so this is a list of what is allowed. Before a function joins it,
//! check all of this:
//!
//! - It loads nothing, starts nothing, and builds no reference while it computes. `WEBSERVICE`,
//!   `IMAGE`, `HYPERLINK`, `INDIRECT`, and `OFFSET` stay out for this reason.
//! - It fills one cell only. `FILTER`, `SORT`, or `UNIQUE` fill several.
//! - It gives the same result in every language of Excel. `TEXT`, `VALUE`, `DATEVALUE`, `FIXED`, and
//!   `DOLLAR` do not: German Excel reads the format "yyyy" as four letters.
//! - It gives the same result each time, so no random numbers. `TODAY` and `NOW` are the exception.
//! - Its loops end soon, whatever its arguments are. Otherwise, it gets a limit, see
//!   [`Function::limited`]: nothing can interrupt a computation.
//! - Its text cannot grow beyond the bounds of its [`ResultText`]. `REPT` stays out for this reason.
//! - LibreOffice gets the same result for the example in the tests.
//!
//! The tool which creates tables names all these functions to the model. A test of the app compares
//! both lists, so change them together.

use Argument::{Array, CellPosition, Cells, Criterion, Position, Range, Text, TextCells, Value};

/// The most arguments Excel allows for a function which takes any number of them.
const MAX_ARGUMENTS: usize = 255;

/// What an argument of a function may be.
///
/// Excel reads our formulas as those of single cells: where a function takes one value, it would
/// silently pick one cell of a range. The computation here would not, so a range is only allowed
/// where a function really takes one.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) enum Argument {
    /// One value, e.g., a number, a condition, or a single cell.
    Value,

    /// One value which the function reads as text.
    Text,

    /// Any number of cells, or one value.
    Cells,

    /// Any number of cells whose content becomes text, or one value which the function reads as text.
    TextCells,

    /// Cells, never a value.
    Range,

    /// The condition of a function such as `SUMIF`, e.g., `">100"`.
    Criterion,

    /// An expression over whole ranges, e.g., `(A2:A9="x")*B2:B9`.
    Array,

    /// Cells of which only the position counts, never the content.
    Position,

    /// A single cell of which only the position counts.
    CellPosition,
}

/// How long the text can be which a function returns.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) enum ResultText {
    /// A number, a boolean, or a text of a few characters.
    Short,

    /// No longer than the longest argument, or the longest cell of a range.
    LongestArgument,

    /// No longer than all arguments together.
    AllArguments,

    /// All arguments, with the first one between any two of them.
    Joined,

    /// The first argument, in which the third one may replace every character.
    Substituted,

    /// The longest argument in another case, which can take up to three characters for one.
    ChangedCase,
}

/// What must not get too large, mostly because the function takes one step per unit of it.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub(super) enum ArgumentLimit {
    None,

    /// An argument, regardless of its sign.
    Argument { index: usize, maximum: u32 },

    /// The difference between the first two arguments, regardless of its sign.
    Difference { maximum: u32 },
}

/// A function a formula may use.
#[derive(Debug, Clone, Copy)]
pub(super) struct Function {
    /// The English name, as users write it.
    pub(super) name: &'static str,

    pub(super) result_text: ResultText,

    /// How many times the function goes through the cells it reads, roughly. This was measured: a unit of
    /// effort takes about 60 nanoseconds on a laptop.
    pub(super) passes: u32,

    /// The work of the function regardless of the cells it reads, in units of one cell.
    pub(super) fixed_effort: u64,

    pub(super) limit: ArgumentLimit,

    /// Whether the function looks for the text of its first argument in its second one.
    pub(super) searches_text: bool,

    /// Whether the function takes a whole range in place of one value within an expression over ranges, as
    /// `YEAR` does in `SUMPRODUCT(--(YEAR(A2:A9)=2026))`. The library supports this for some functions only:
    /// `ROUND` fails there, and `ISNUMBER` returns a wrong result.
    pub(super) takes_arrays: bool,

    /// Whether Excel knows the function only since 2010 or later. Its name has a prefix in the file then.
    pub(super) is_recent: bool,

    required: usize,
    arguments: &'static [Argument],

    /// How many of the last arguments may repeat, as a group.
    repeated: usize,
}

impl Function {
    const fn new(name: &'static str, required: usize, arguments: &'static [Argument]) -> Self {
        Self {
            name,
            result_text: ResultText::Short,
            passes: 1,
            fixed_effort: 0,
            limit: ArgumentLimit::None,
            searches_text: false,
            takes_arrays: false,
            is_recent: false,
            required,
            arguments,
            repeated: 0,
        }
    }

    const fn repeating(mut self, last_arguments: usize) -> Self {
        self.repeated = last_arguments;
        self
    }

    const fn text(mut self, result_text: ResultText) -> Self {
        self.result_text = result_text;
        self
    }

    const fn passes(mut self, passes: u32) -> Self {
        self.passes = passes;
        self
    }

    const fn fixed_effort(mut self, effort: u64) -> Self {
        self.fixed_effort = effort;
        self
    }

    /// Makes the function result in `#NUM!` when the argument exceeds the maximum.
    const fn limited(mut self, index: usize, maximum: u32) -> Self {
        self.limit = ArgumentLimit::Argument { index, maximum };
        self
    }

    /// Makes the function result in `#NUM!` when its first two arguments are further apart.
    const fn limited_difference(mut self, maximum: u32) -> Self {
        self.limit = ArgumentLimit::Difference { maximum };
        self
    }

    const fn searching_text(mut self) -> Self {
        self.searches_text = true;
        self
    }

    const fn arrays(mut self) -> Self {
        self.takes_arrays = true;
        self
    }

    const fn recent(mut self) -> Self {
        self.is_recent = true;
        self
    }

    /// The argument in which the function looks for the text of the argument at the index, if it does.
    pub(super) fn searched_argument(&self, index: usize) -> Option<usize> {
        match self.argument(index) {
            Some(Criterion) => index.checked_sub(1),
            Some(_) if self.searches_text && index == 0 => Some(1),
            _ => None,
        }
    }

    /// What the argument at the index may be, or none when the function takes fewer arguments.
    pub(super) fn argument(&self, index: usize) -> Option<Argument> {
        if let Some(argument) = self.arguments.get(index) {
            return Some(*argument);
        }

        if self.repeated == 0 || index >= MAX_ARGUMENTS {
            return None;
        }

        let position_in_group = (index - self.arguments.len()) % self.repeated;
        self.arguments.get(self.arguments.len() - self.repeated + position_in_group).copied()
    }

    /// Whether the function can be called with this number of arguments.
    ///
    /// Excel takes a file for damaged when a formula in it has too many or too few arguments, even
    /// where the formula would catch the error.
    pub(super) fn accepts_argument_count(&self, count: usize) -> bool {
        if count < self.required || count > MAX_ARGUMENTS {
            return false;
        }

        if count <= self.arguments.len() {
            return true;
        }

        self.repeated > 0 && (count - self.arguments.len()).is_multiple_of(self.repeated)
    }
}

/// The most days between two dates whose working days are counted, about 54 years.
const MAX_DAYS: u32 = 20_000;

/// The effort of counting the working days among [`MAX_DAYS`] days.
const DAY_BY_DAY_EFFORT: u64 = 32_000;

/// The most steps a function may take for one of its arguments, such as the periods of a loan.
const MAX_STEPS: u32 = 10_000;

/// The effort of a function which takes [`MAX_STEPS`] steps.
const STEP_BY_STEP_EFFORT: u64 = 10_000;

/// The largest number whose factorial fits into a cell is 170.
const MAX_FACTORIAL: u32 = 170;

/// The last character which every system gives the same number. Beyond it, `CHAR` depends on the system.
const MAX_ASCII: u32 = 127;

/// All functions a formula may use, sorted by name within each group.
pub(super) const FUNCTIONS: &[Function] = &[
    //
    // Numbers:
    //
    Function::new("ABS", 1, &[Value]).arrays(),
    Function::new("ACOS", 1, &[Value]),
    Function::new("ASIN", 1, &[Value]),
    Function::new("ATAN", 1, &[Value]),
    Function::new("ATAN2", 2, &[Value, Value]),
    Function::new("CEILING", 2, &[Value, Value]),
    Function::new("COMBIN", 2, &[Value, Value]).limited(1, MAX_STEPS).fixed_effort(STEP_BY_STEP_EFFORT),
    Function::new("COS", 1, &[Value]),
    Function::new("DEGREES", 1, &[Value]),
    Function::new("EVEN", 1, &[Value]),
    Function::new("EXP", 1, &[Value]),
    Function::new("FACT", 1, &[Value]).limited(0, MAX_FACTORIAL),
    Function::new("FLOOR", 2, &[Value, Value]),
    Function::new("GCD", 1, &[Cells]).repeating(1),
    Function::new("INT", 1, &[Value]).arrays(),
    Function::new("LCM", 1, &[Cells]).repeating(1),
    Function::new("LN", 1, &[Value]),
    Function::new("LOG", 1, &[Value, Value]),
    Function::new("LOG10", 1, &[Value]),
    Function::new("MOD", 2, &[Value, Value]),
    Function::new("MROUND", 2, &[Value, Value]),
    Function::new("ODD", 1, &[Value]),
    Function::new("PI", 0, &[]),
    Function::new("POWER", 2, &[Value, Value]),
    Function::new("PRODUCT", 1, &[Cells]).repeating(1),
    Function::new("QUOTIENT", 2, &[Value, Value]),
    Function::new("RADIANS", 1, &[Value]),
    Function::new("ROUND", 2, &[Value, Value]),
    Function::new("ROUNDDOWN", 2, &[Value, Value]),
    Function::new("ROUNDUP", 2, &[Value, Value]),
    Function::new("SIGN", 1, &[Value]),
    Function::new("SIN", 1, &[Value]),
    Function::new("SQRT", 1, &[Value]),
    Function::new("SUBTOTAL", 2, &[Value, Range]).repeating(1).passes(2),
    Function::new("SUM", 1, &[Cells]).repeating(1),
    Function::new("SUMIF", 2, &[Range, Criterion, Range]).passes(4),
    Function::new("SUMIFS", 3, &[Range, Range, Criterion]).repeating(2).passes(4),
    Function::new("SUMPRODUCT", 1, &[Array]).repeating(1).passes(8),
    Function::new("SUMSQ", 1, &[Cells]).repeating(1),
    Function::new("TAN", 1, &[Value]),
    Function::new("TRUNC", 1, &[Value, Value]),

    //
    // Logic and information:
    //
    Function::new("AND", 1, &[Cells]).repeating(1),
    Function::new("CHOOSE", 2, &[Value, Value]).repeating(1).text(ResultText::LongestArgument),
    Function::new("IF", 2, &[Value, Value, Value]).text(ResultText::LongestArgument),
    Function::new("IFERROR", 2, &[Value, Value]).text(ResultText::LongestArgument),
    Function::new("IFNA", 2, &[Value, Value]).text(ResultText::LongestArgument).recent(),
    Function::new("IFS", 2, &[Value, Value]).repeating(2).text(ResultText::LongestArgument).recent(),
    Function::new("ISBLANK", 1, &[Value]),
    Function::new("ISERROR", 1, &[Value]),
    Function::new("ISEVEN", 1, &[Value]),
    Function::new("ISNA", 1, &[Value]),
    Function::new("ISNUMBER", 1, &[Value]),
    Function::new("ISODD", 1, &[Value]),
    Function::new("ISTEXT", 1, &[Value]),
    Function::new("NOT", 1, &[Value]),
    Function::new("OR", 1, &[Cells]).repeating(1),
    Function::new("SWITCH", 3, &[Value, Value, Value]).repeating(1).text(ResultText::LongestArgument).recent(),
    Function::new("XOR", 1, &[Cells]).repeating(1).recent(),

    //
    // Text:
    //
    Function::new("CHAR", 1, &[Value]).limited(0, MAX_ASCII),
    Function::new("CONCAT", 1, &[TextCells]).repeating(1).text(ResultText::AllArguments).recent(),
    Function::new("CONCATENATE", 1, &[Text]).repeating(1).text(ResultText::AllArguments),
    Function::new("EXACT", 2, &[Text, Text]),
    Function::new("FIND", 2, &[Text, Text, Value]).searching_text(),
    Function::new("LEFT", 1, &[Text, Value]).text(ResultText::LongestArgument).arrays(),
    Function::new("LEN", 1, &[Text]).arrays(),
    Function::new("LOWER", 1, &[Text]).text(ResultText::ChangedCase),
    Function::new("MID", 3, &[Text, Value, Value]).text(ResultText::LongestArgument),
    Function::new("PROPER", 1, &[Text]).text(ResultText::ChangedCase),
    Function::new("REPLACE", 4, &[Text, Value, Value, Text]).text(ResultText::AllArguments),
    Function::new("RIGHT", 1, &[Text, Value]).text(ResultText::LongestArgument).arrays(),
    Function::new("SEARCH", 2, &[Text, Text, Value]).searching_text(),
    Function::new("SUBSTITUTE", 3, &[Text, Text, Text, Value]).text(ResultText::Substituted),
    Function::new("TEXTJOIN", 3, &[Text, Value, TextCells]).repeating(1).text(ResultText::Joined).recent(),
    Function::new("TRIM", 1, &[Text]).text(ResultText::LongestArgument),
    Function::new("UNICHAR", 1, &[Value]).recent(),
    Function::new("UPPER", 1, &[Text]).text(ResultText::ChangedCase),

    //
    // Dates and times:
    //
    Function::new("DATE", 3, &[Value, Value, Value]),
    Function::new("DATEDIF", 3, &[Value, Value, Value]),
    Function::new("DAY", 1, &[Value]).arrays(),
    Function::new("DAYS", 2, &[Value, Value]).recent(),
    Function::new("DAYS360", 2, &[Value, Value, Value]),
    Function::new("EDATE", 2, &[Value, Value]),
    Function::new("EOMONTH", 2, &[Value, Value]),
    Function::new("HOUR", 1, &[Value]),
    Function::new("ISOWEEKNUM", 1, &[Value]).recent(),
    Function::new("MINUTE", 1, &[Value]),
    Function::new("MONTH", 1, &[Value]).arrays(),
    Function::new("NETWORKDAYS", 2, &[Value, Value, Cells]).limited_difference(MAX_DAYS).passes(2).fixed_effort(DAY_BY_DAY_EFFORT),
    Function::new("NOW", 0, &[]),
    Function::new("SECOND", 1, &[Value]),
    Function::new("TIME", 3, &[Value, Value, Value]),
    Function::new("TODAY", 0, &[]),
    Function::new("WEEKDAY", 1, &[Value, Value]).arrays(),
    Function::new("WEEKNUM", 1, &[Value, Value]),
    Function::new("WORKDAY", 2, &[Value, Value, Cells]).limited(1, MAX_STEPS).passes(2).fixed_effort(STEP_BY_STEP_EFFORT),
    Function::new("YEAR", 1, &[Value]).arrays(),
    Function::new("YEARFRAC", 2, &[Value, Value, Value]),

    //
    // Statistics:
    //
    Function::new("AVEDEV", 1, &[Cells]).repeating(1).passes(2),
    Function::new("AVERAGE", 1, &[Cells]).repeating(1),
    Function::new("AVERAGEIF", 2, &[Range, Criterion, Range]).passes(4),
    Function::new("AVERAGEIFS", 3, &[Range, Range, Criterion]).repeating(2).passes(4),
    Function::new("CONFIDENCE.NORM", 3, &[Value, Value, Value]).recent(),
    Function::new("CORREL", 2, &[Range, Range]).passes(2),
    Function::new("COUNT", 1, &[Cells]).repeating(1),
    Function::new("COUNTA", 1, &[Cells]).repeating(1),
    Function::new("COUNTBLANK", 1, &[Range]),
    Function::new("COUNTIF", 2, &[Range, Criterion]).passes(4),
    Function::new("COUNTIFS", 2, &[Range, Criterion]).repeating(2).passes(4),
    Function::new("COVARIANCE.P", 2, &[Range, Range]).passes(2).recent(),
    Function::new("COVARIANCE.S", 2, &[Range, Range]).passes(2).recent(),
    Function::new("FORECAST.LINEAR", 3, &[Value, Range, Range]).passes(2).recent(),
    Function::new("GEOMEAN", 1, &[Cells]).repeating(1),
    Function::new("HARMEAN", 1, &[Cells]).repeating(1),
    Function::new("INTERCEPT", 2, &[Range, Range]).passes(2),
    Function::new("LARGE", 2, &[Range, Value]).passes(8),
    Function::new("MAX", 1, &[Cells]).repeating(1),
    Function::new("MAXIFS", 3, &[Range, Range, Criterion]).repeating(2).passes(4).recent(),
    Function::new("MEDIAN", 1, &[Cells]).repeating(1).passes(8),
    Function::new("MIN", 1, &[Cells]).repeating(1),
    Function::new("MINIFS", 3, &[Range, Range, Criterion]).repeating(2).passes(4).recent(),
    Function::new("MODE.SNGL", 1, &[Cells]).repeating(1).passes(4).recent(),
    Function::new("NORM.DIST", 4, &[Value, Value, Value, Value]).recent(),
    Function::new("NORM.INV", 3, &[Value, Value, Value]).recent(),
    Function::new("NORM.S.DIST", 2, &[Value, Value]).recent(),
    Function::new("NORM.S.INV", 1, &[Value]).recent(),
    Function::new("PERCENTILE.INC", 2, &[Range, Value]).passes(8).recent(),
    Function::new("QUARTILE.INC", 2, &[Range, Value]).passes(8).recent(),
    Function::new("RANK.AVG", 2, &[Value, Range, Value]).passes(2).recent(),
    Function::new("RANK.EQ", 2, &[Value, Range, Value]).passes(2).recent(),
    Function::new("RSQ", 2, &[Range, Range]).passes(2),
    Function::new("SLOPE", 2, &[Range, Range]).passes(2),
    Function::new("SMALL", 2, &[Range, Value]).passes(8),
    Function::new("STANDARDIZE", 3, &[Value, Value, Value]),
    Function::new("STDEV", 1, &[Cells]).repeating(1).passes(2),
    Function::new("STDEV.P", 1, &[Cells]).repeating(1).passes(2).recent(),
    Function::new("STDEV.S", 1, &[Cells]).repeating(1).passes(2).recent(),
    Function::new("VAR.P", 1, &[Cells]).repeating(1).passes(2).recent(),
    Function::new("VAR.S", 1, &[Cells]).repeating(1).passes(2).recent(),

    //
    // Lookup:
    //
    Function::new("COLUMN", 0, &[CellPosition]),
    Function::new("COLUMNS", 1, &[Position]),
    Function::new("HLOOKUP", 3, &[Value, Range, Value, Value]).searching_text().passes(8).text(ResultText::LongestArgument),
    Function::new("INDEX", 2, &[Range, Value, Value]).text(ResultText::LongestArgument),
    Function::new("MATCH", 2, &[Value, Range, Value]).searching_text().passes(2),
    Function::new("ROW", 0, &[CellPosition]),
    Function::new("ROWS", 1, &[Position]),
    Function::new("VLOOKUP", 3, &[Value, Range, Value, Value]).searching_text().passes(8).text(ResultText::LongestArgument),
    Function::new("XLOOKUP", 3, &[Value, Range, Range, Value, Value, Value]).searching_text().passes(2).text(ResultText::LongestArgument).recent(),
    Function::new("XMATCH", 2, &[Value, Range, Value, Value]).searching_text().passes(2).recent(),

    //
    // Finance:
    //
    Function::new("CUMIPMT", 6, &[Value, Value, Value, Value, Value, Value]).limited(4, MAX_STEPS).fixed_effort(STEP_BY_STEP_EFFORT),
    Function::new("CUMPRINC", 6, &[Value, Value, Value, Value, Value, Value]).limited(4, MAX_STEPS).fixed_effort(STEP_BY_STEP_EFFORT),
    Function::new("DB", 4, &[Value, Value, Value, Value, Value]).limited(3, MAX_STEPS).fixed_effort(STEP_BY_STEP_EFFORT),
    Function::new("DDB", 4, &[Value, Value, Value, Value, Value]),
    Function::new("EFFECT", 2, &[Value, Value]),
    Function::new("FV", 3, &[Value, Value, Value, Value, Value]),
    Function::new("IPMT", 4, &[Value, Value, Value, Value, Value, Value]),
    Function::new("IRR", 1, &[Range, Value]).passes(100),
    Function::new("MIRR", 3, &[Range, Value, Value]).passes(2),
    Function::new("NOMINAL", 2, &[Value, Value]),
    Function::new("NPER", 3, &[Value, Value, Value, Value, Value]),
    Function::new("NPV", 2, &[Value, Cells]).repeating(1).passes(2),
    Function::new("PMT", 3, &[Value, Value, Value, Value, Value]),
    Function::new("PPMT", 4, &[Value, Value, Value, Value, Value, Value]),
    Function::new("PV", 3, &[Value, Value, Value, Value, Value]),
    Function::new("RATE", 3, &[Value, Value, Value, Value, Value, Value]),
    Function::new("RRI", 3, &[Value, Value, Value]).recent(),
    Function::new("SLN", 3, &[Value, Value, Value]),
    Function::new("SYD", 4, &[Value, Value, Value, Value]),
    Function::new("XIRR", 2, &[Range, Range, Value]).passes(100),
    Function::new("XNPV", 3, &[Value, Range, Range]).passes(2),
];

/// Finds a function by its English name.
pub(super) fn find(name: &str) -> Option<&'static Function> {
    FUNCTIONS.iter().find(|function| function.name.eq_ignore_ascii_case(name))
}