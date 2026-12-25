namespace AIStudio.Tools.Tables;

/// <summary>
/// The functions which the formulas of a table can use.
/// </summary>
/// <remarks>
/// The runtime decides about them, and says there why some are missing, see
/// runtime/src/spreadsheet_formulas/functions.rs. This list tells a model about them before it writes a table, so both
/// have to name the same functions; FormulaRuntimeAgreementTests compares them.
/// </remarks>
internal static class TableFormulaFunctions
{
    /// <summary>
    /// The English names of the functions, sorted by name within each group.
    /// </summary>
    public static readonly IReadOnlyList<string> NAMES =
    [
        // Numbers:
        "ABS", "ACOS", "ASIN", "ATAN", "ATAN2", "CEILING", "COMBIN", "COS", "DEGREES", "EVEN", "EXP", "FACT", "FLOOR", "GCD", "INT", "LCM", "LN",
        "LOG", "LOG10", "MOD", "MROUND", "ODD", "PI", "POWER", "PRODUCT", "QUOTIENT", "RADIANS", "ROUND", "ROUNDDOWN", "ROUNDUP", "SIGN", "SIN",
        "SQRT", "SUBTOTAL", "SUM", "SUMIF", "SUMIFS", "SUMPRODUCT", "SUMSQ", "TAN", "TRUNC",

        // Logic and information:
        "AND", "CHOOSE", "IF", "IFERROR", "IFNA", "IFS", "ISBLANK", "ISERROR", "ISEVEN", "ISNA", "ISNUMBER", "ISODD", "ISTEXT", "NOT", "OR", "SWITCH",
        "XOR",

        // Text:
        "CHAR", "CONCAT", "CONCATENATE", "EXACT", "FIND", "LEFT", "LEN", "LOWER", "MID", "PROPER", "REPLACE", "RIGHT", "SEARCH", "SUBSTITUTE",
        "TEXTJOIN", "TRIM", "UNICHAR", "UPPER",

        // Dates and times:
        "DATE", "DATEDIF", "DAY", "DAYS", "DAYS360", "EDATE", "EOMONTH", "HOUR", "ISOWEEKNUM", "MINUTE", "MONTH", "NETWORKDAYS", "NOW", "SECOND",
        "TIME", "TODAY", "WEEKDAY", "WEEKNUM", "WORKDAY", "YEAR", "YEARFRAC",

        // Statistics:
        "AVEDEV", "AVERAGE", "AVERAGEIF", "AVERAGEIFS", "CONFIDENCE.NORM", "CORREL", "COUNT", "COUNTA", "COUNTBLANK", "COUNTIF", "COUNTIFS",
        "COVARIANCE.P", "COVARIANCE.S", "FORECAST.LINEAR", "GEOMEAN", "HARMEAN", "INTERCEPT", "LARGE", "MAX", "MAXIFS", "MEDIAN", "MIN", "MINIFS",
        "MODE.SNGL", "NORM.DIST", "NORM.INV", "NORM.S.DIST", "NORM.S.INV", "PERCENTILE.INC", "QUARTILE.INC", "RANK.AVG", "RANK.EQ", "RSQ", "SLOPE",
        "SMALL", "STANDARDIZE", "STDEV", "STDEV.P", "STDEV.S", "VAR.P", "VAR.S",

        // Lookup:
        "COLUMN", "COLUMNS", "HLOOKUP", "INDEX", "MATCH", "ROW", "ROWS", "VLOOKUP", "XLOOKUP", "XMATCH",

        // Finance:
        "CUMIPMT", "CUMPRINC", "DB", "DDB", "EFFECT", "FV", "IPMT", "IRR", "MIRR", "NOMINAL", "NPER", "NPV", "PMT", "PPMT", "PV", "RATE", "RRI",
        "SLN", "SYD", "XIRR", "XNPV",
    ];
}