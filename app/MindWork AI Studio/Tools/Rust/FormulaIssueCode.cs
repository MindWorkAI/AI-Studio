namespace AIStudio.Tools.Rust;

/// <summary>
/// Why the runtime could not compute a formula, or not use the name of an input value.
/// </summary>
/// <remarks>
/// UNKNOWN comes first on purpose, see ModelImageErrorCode. The runtime decides about each of the others, in
/// runtime/src/spreadsheet_formulas/issue.rs.
/// </remarks>
public enum FormulaIssueCode
{
    /// <summary>
    /// The runtime answered with a code this version does not know.
    /// </summary>
    UNKNOWN,

    /// <summary>
    /// The name of an input value is not one Excel accepts, e.g., because it contains a space or looks like a cell.
    /// </summary>
    INVALID_INPUT_NAME,

    /// <summary>
    /// Another input value has the same name; Excel ignores the case.
    /// </summary>
    DUPLICATE_INPUT_NAME,

    /// <summary>
    /// The formula is longer than Excel allows.
    /// </summary>
    FORMULA_TOO_LONG,

    /// <summary>
    /// The formula contains more nested parentheses than Excel allows.
    /// </summary>
    NESTED_TOO_DEEPLY,

    /// <summary>
    /// The formula cannot be read. When a parenthesis lacks its counterpart, the subject is that parenthesis.
    /// </summary>
    SYNTAX_ERROR,

    /// <summary>
    /// The formula uses something which AI Studio leaves out on purpose, such as a constant array.
    /// </summary>
    NOT_SUPPORTED,

    /// <summary>
    /// The formula calls a function which does not exist or which AI Studio does not compute.
    /// </summary>
    FUNCTION_NOT_AVAILABLE,

    /// <summary>
    /// A function has too many or too few arguments.
    /// </summary>
    WRONG_ARGUMENT_COUNT,

    /// <summary>
    /// An argument is empty which the function needs.
    /// </summary>
    ARGUMENT_MISSING,

    /// <summary>
    /// The formula reads another sheet or another file.
    /// </summary>
    OTHER_SHEET,

    /// <summary>
    /// The formula reads a cell outside the table.
    /// </summary>
    OUTSIDE_TABLE,

    /// <summary>
    /// The formula uses a name which no input value has.
    /// </summary>
    UNKNOWN_NAME,

    /// <summary>
    /// There is a range where only one value fits.
    /// </summary>
    RANGE_NOT_ALLOWED,

    /// <summary>
    /// There is a value where the function needs a range.
    /// </summary>
    RANGE_REQUIRED,

    /// <summary>
    /// The ranges of a function have to be of the same size, but are not.
    /// </summary>
    RANGES_DIFFER,

    /// <summary>
    /// The function needs a range which is one row or one column.
    /// </summary>
    LINE_REQUIRED,

    /// <summary>
    /// The result would fill several cells.
    /// </summary>
    SEVERAL_CELLS,

    /// <summary>
    /// A text within the formula is longer than Excel allows.
    /// </summary>
    TEXT_TOO_LONG,

    /// <summary>
    /// A text stands for a number or a date, which each language of Excel reads differently.
    /// </summary>
    DEPENDS_ON_LANGUAGE,

    /// <summary>
    /// The formula depends on its own result.
    /// </summary>
    CIRCULAR_REFERENCE,

    /// <summary>
    /// The text which the formula puts together could become far too long.
    /// </summary>
    TEXT_GROWS_TOO_LARGE,

    /// <summary>
    /// All formulas together would take too long to compute.
    /// </summary>
    TOO_MUCH_WORK,

    /// <summary>
    /// The result is longer than a cell of Excel can hold.
    /// </summary>
    RESULT_TOO_LONG,

    /// <summary>
    /// A function which joins the text of whole ranges reads a number with decimals, whose text cannot be told in the way Excel writes it.
    /// </summary>
    DECIMALS_IN_JOINED_TEXT,

    /// <summary>
    /// The result is an error, such as #DIV/0!, which is the subject.
    /// </summary>
    RESULT_IS_ERROR,
}