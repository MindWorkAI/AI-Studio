use std::time::{Duration, Instant};

use examples::{EXAMPLES, Expected};
use functions::FUNCTIONS;

use super::*;

mod examples;

/// The time a hostile table may take at most until we refuse it, on a busy build machine as well.
const TIME_TO_REFUSE: Duration = Duration::from_secs(20);

fn number(value: f64) -> CellValue {
    CellValue::Number(value)
}

fn text(value: &str) -> CellValue {
    CellValue::Text(value.to_string())
}

fn formula(value: &str) -> CellValue {
    CellValue::Formula(value.to_string())
}

fn at(row: usize, column: usize) -> Position {
    Position { row, column }
}

fn request(rows: Vec<Vec<CellValue>>, inputs: Vec<(&str, CellValue)>) -> ComputeFormulasRequest {
    ComputeFormulasRequest {
        rows,
        inputs: inputs.into_iter().map(|(name, value)| InputValue { name: name.to_string(), value }).collect(),
        uses_decimal_comma: false,
    }
}

/// Computes a table on a stack as large as that of the handler.
fn compute_request(request: ComputeFormulasRequest) -> ComputeFormulasResponse {
    thread::Builder::new()
        .stack_size(STACK_BYTES)
        .spawn(move || compute(request).expect("the computation works"))
        .expect("the thread starts")
        .join()
        .expect("the computation ends")
}

/// The table which the examples read, in the columns A to G. Column H takes the formulas.
fn example_rows() -> Vec<Vec<CellValue>> {
    vec![
        vec![text("Item"), text("Price"), text("Amount"), text("Day"), text("Flow"), text("Flag"), text("Empty"), text("Result")],
        vec![text("Tea"), number(1.1), number(3.0), number(46_000.0), number(-1_000.0), CellValue::Boolean(true), CellValue::Empty],
        vec![text("Milk"), number(2.5), number(2.0), number(46_031.0), number(200.0), CellValue::Boolean(false), CellValue::Empty],
        vec![text("Tea"), number(4.0), number(5.0), number(46_060.0), number(300.0), CellValue::Boolean(true), CellValue::Empty],
        vec![text("Bread"), number(3.2), number(1.0), number(46_090.0), number(400.0), CellValue::Boolean(false), CellValue::Empty],
        vec![text("Milk"), number(2.4), number(4.0), number(46_121.0), number(250.0), CellValue::Boolean(false), CellValue::Empty],
        vec![text("Coffee"), number(7.25), number(2.0), number(46_152.0), number(150.0), CellValue::Boolean(true), CellValue::Empty],
    ]
}

/// Puts formulas next to the table of the examples, one per row, starting with cell H2.
fn request_with(formulas: &[String]) -> ComputeFormulasRequest {
    let mut rows = example_rows();
    for (index, value) in formulas.iter().enumerate() {
        if index + 1 >= rows.len() {
            rows.push(vec![CellValue::Empty; 7]);
        }

        rows[index + 1].push(formula(value));
    }

    request(rows, vec![("Rate", number(0.05)), ("Überschuss", number(7.0))])
}

/// Computes a single formula in cell H2, next to the table of the examples.
fn compute_one(value: &str) -> ComputeFormulasResponse {
    compute_request(request_with(&[value.to_string()]))
}

fn result_of(value: &str) -> FormulaResult {
    let mut response = compute_one(value);
    assert_eq!(response.issues, [], "{value}");
    response.results.remove(0)
}

fn issue_of(value: &str) -> FormulaIssue {
    let mut response = compute_one(value);
    assert!(response.results.is_empty(), "{value} results in {:?}", response.results);
    assert_eq!(response.issues.len(), 1, "{value}: {:?}", response.issues);
    response.issues.remove(0)
}

/// A table with a value and a formula in each row.
fn column_of(rows: usize, value_of: impl Fn(usize) -> CellValue, formula_of: impl Fn(usize) -> String) -> Vec<Vec<CellValue>> {
    let mut table = vec![vec![text("Value"), text("Result")]];
    table.extend((2..rows + 2).map(|row| vec![value_of(row), formula(&formula_of(row))]));
    table
}

fn is_close(actual: f64, expected: f64) -> bool {
    (actual - expected).abs() <= 1e-9_f64.max(expected.abs() * 1e-12)
}

//
// Results:
//

#[test]
fn computes_an_example_of_every_function() {
    let formulas: Vec<String> = EXAMPLES.iter().map(|(example, _)| format!("={example}")).collect();
    let response = compute_request(request_with(&formulas));
    assert_eq!(response.issues, []);
    assert_eq!(response.results.len(), EXAMPLES.len());

    for (result, (example, expected)) in response.results.iter().zip(EXAMPLES) {
        let is_equal = match (&result.value, expected) {
            (CellValue::Number(actual), Expected::Number(expected)) => is_close(*actual, *expected),
            (CellValue::Text(actual), Expected::Text(expected)) => actual == expected,
            (CellValue::Boolean(actual), Expected::Boolean(expected)) => actual == expected,
            _ => false,
        };

        assert!(is_equal, "{example} results in {:?}", result.value);
    }

    let has_example = |name: &str| {
        EXAMPLES.iter().any(|(example, _)| {
            example.match_indices(&format!("{name}(")).any(|(index, _)| !example[..index].ends_with(|before: char| before.is_ascii_alphanumeric() || before == '.'))
        })
    };

    let missing: Vec<&str> = FUNCTIONS.iter().map(|function| function.name).filter(|name| !has_example(name)).collect();
    assert_eq!(missing, Vec::<&str>::new());
}

#[test]
fn lists_every_function_once() {
    let names: HashSet<&str> = FUNCTIONS.iter().map(|function| function.name).collect();
    assert_eq!(names.len(), FUNCTIONS.len());
}

#[test]
fn computes_formulas_which_read_other_formulas() {
    let rows = vec![
        vec![text("Value"), text("Double"), text("Share")],
        vec![number(1.0), formula("=A2*2"), formula("=B2/B$4")],
        vec![number(3.0), formula("=A3*2"), formula("=B3/B$4")],
        vec![text("Sum"), formula("=SUM(B2:B3)"), formula("=SUM(C2:C3)")],
    ];

    let response = compute_request(request(rows, Vec::new()));
    assert_eq!(response.issues, []);
    let results: Vec<_> = response.results.into_iter().map(|result| (result.cell, result.value)).collect();
    assert_eq!(results, [
        (at(2, 2), number(2.0)),
        (at(2, 3), number(0.25)),
        (at(3, 2), number(6.0)),
        (at(3, 3), number(0.75)),
        (at(4, 2), number(8.0)),
        (at(4, 3), number(1.0)),
    ]);
}

#[test]
fn computes_long_chains() {
    for is_upward in [false, true] {
        let rows = 20_000;
        let table = column_of(rows, |_| number(1.0), |row| match (is_upward, row) {
            (false, 2) => "=A2".to_string(),
            (false, _) => format!("=B{}+A{row}", row - 1),
            (true, _) if row == rows + 1 => format!("=A{row}"),
            (true, _) => format!("=B{}+A{row}", row + 1),
        });

        let response = compute_request(request(table, Vec::new()));
        assert_eq!(response.issues, []);
        let total = if is_upward { response.results.first() } else { response.results.last() };
        assert_eq!(total.map(|result| result.value.clone()), Some(number(rows as f64)));
    }
}

#[test]
fn computes_no_formula_at_all() {
    let response = compute_request(request(Vec::new(), Vec::new()));
    assert!(response.success);
    assert!(response.issues.is_empty() && response.results.is_empty());
}

#[test]
fn takes_the_date_of_the_user() {
    let today = (chrono::Local::now().date_naive() - chrono::NaiveDate::from_ymd_opt(1899, 12, 30).unwrap()).num_days() as f64;
    let CellValue::Number(result) = result_of("=TODAY()").value else {
        panic!("a date is a number");
    };

    // The day may change while the test runs:
    assert!(result == today || result == today + 1.0, "{result} is not {today}");
}

#[test]
fn writes_numbers_within_texts_as_excel_does() {
    let expected = [
        ("=B2*3&\" €\"", "3.3 €", "3,3 €"),
        ("=0.1+0.2&\"\"", "0.3", "0,3"),
        ("=1/3&\"\"", "0.333333333333333", "0,333333333333333"),
        ("=CONCATENATE(A2,\": \",B2)", "Tea: 1.1", "Tea: 1,1"),
        ("=C2&\" of \"&SUM(C2:C7)", "3 of 17", "3 of 17"),
        ("=LEFT(B2,2)&\"!\"", "1.!", "1,!"),
        ("=0&\"\"", "0", "0"),
        ("=-1234567&\"\"", "-1234567", "-1234567"),
    ];

    for (value, with_point, with_comma) in expected {
        assert_eq!(result_of(value).value, text(with_point), "{value}");

        let mut request = request_with(&[value.to_string()]);
        request.uses_decimal_comma = true;
        assert_eq!(compute_request(request).results[0].value, text(with_comma), "{value}");
    }
}

#[test]
fn reads_conditions_in_every_language_alike() {
    let mut request = request_with(&["=COUNTIF(B2:B7,\">\"&B4/1.6)".to_string()]);
    request.uses_decimal_comma = true;
    assert_eq!(compute_request(request).results[0].value, number(3.0));
}

//
// The notation of the file:
//

#[test]
fn writes_formulas_in_the_notation_of_excel() {
    let expected = [
        ("=SUM(B2:B4)", "SUM(B2:B4)"),
        ("  = sum( b2:b4 ) ", "SUM(B2:B4)"),
        ("=XLOOKUP(A2,A2:A4,B2:B4)", "_xlfn.XLOOKUP(A2,A2:A4,B2:B4)"),
        ("=_xlfn.XLOOKUP(A2,A2:A4,B2:B4)", "_xlfn.XLOOKUP(A2,A2:A4,B2:B4)"),
        ("=STDEV.S(B2:B4)+STDEV(B2:B4)", "_xlfn.STDEV.S(B2:B4)+STDEV(B2:B4)"),
        ("=DAYS(D4,D2)", "_xlfn.DAYS(D4,D2)"),
        ("=CEILING(B2,1)", "CEILING(B2,1)"),
        ("=$B$2*B$3+$B4", "$B$2*B$3+$B4"),
        ("=1e-10+1.5E+3", "1E-10+1500"),
        ("=(B2+C2)*2", "(B2+C2)*2"),
        ("=\"XLOOKUP(\"&A2&\"a\"\"b\"", "\"XLOOKUP(\"&A2&\"a\"\"b\""),
        ("=rate*überschuss", "Rate*Überschuss"),
        ("=\"Rate\"&Rate", "\"Rate\"&Rate"),
        ("=IF(B2>1,,2)", "IF(B2>1,,2)"),
        ("=100 %", "100%"),
    ];

    for (value, notation) in expected {
        assert_eq!(result_of(value).formula, notation, "{value}");
    }
}

//
// Names of input values:
//

#[test]
fn takes_names_in_every_script() {
    for name in ["Zinssatz", "Überschuss", "straße", "日本", "한국", "Łódź", "Größe_2", "Rate.Jahr", "_intern", "R2D2", "Zins1", "RATE", "ABCD1"] {
        let table = vec![vec![text("Result")], vec![formula(&format!("={name}*2+{}", name.to_lowercase()))]];
        let response = compute_request(request(table, vec![(name, number(2.0))]));
        assert_eq!(response.issues, [], "{name}");
        assert_eq!(response.input_names, [name]);
        assert_eq!(response.results[0].value, number(6.0));
        assert_eq!(response.results[0].formula, format!("{name}*2+{name}"));
    }
}

#[test]
fn takes_decomposed_names() {
    let composed = "Gr\u{00f6}\u{00df}e";
    let decomposed = "Gro\u{0308}\u{00df}e";
    for (name, used) in [(composed, decomposed), (decomposed, composed), (decomposed, decomposed)] {
        let table = vec![vec![text("Result")], vec![formula(&format!("={used}*2"))]];
        let response = compute_request(request(table, vec![(name, number(2.0))]));
        assert_eq!(response.issues, []);
        assert_eq!(response.input_names, [composed]);
        assert_eq!(response.results[0].formula, format!("{composed}*2"));
    }
}

#[test]
fn refuses_names_which_excel_refuses() {
    for name in ["", " ", "Zins satz", "1Zins", "Q1", "CO2", "xfd1", "R", "c", "R1C1", "R2", "TRUE", "false", "_xlfn.A", "_XL_input_1_", "a-b", "a!b", "€", &"a".repeat(256)] {
        let response = compute_request(request(vec![vec![text("Result")]], vec![(name, number(2.0))]));
        assert_eq!(response.issues.len(), 1, "{name}");
        assert_eq!(response.issues[0].code, FormulaIssueCode::InvalidInputName);
        assert_eq!(response.issues[0].subject, name.trim());
        assert_eq!(response.issues[0].cell, None);
    }

    let response = compute_request(request(Vec::new(), vec![("Größe", number(1.0)), ("GRÖSSE", number(2.0)), ("größe", number(3.0))]));
    assert!(response.issues.iter().all(|issue| issue.code == FormulaIssueCode::DuplicateInputName));
    assert!(!response.issues.is_empty());
}

#[test]
fn takes_inputs_of_every_kind() {
    let table = vec![vec![text("Result")], vec![formula("=IF(Aktiv,Titel&\" \"&Betrag,Leer)")]];
    let inputs = vec![("Aktiv", CellValue::Boolean(true)), ("Titel", text("Summe")), ("Betrag", number(1.5)), ("Leer", CellValue::Empty)];
    let response = compute_request(request(table, inputs));
    assert_eq!(response.issues, []);
    assert_eq!(response.results[0].value, text("Summe 1.5"));
}

#[test]
fn refuses_a_formula_as_an_input() {
    assert!(compute(request(Vec::new(), vec![("Rate", formula("=1+1"))])).is_err());
}

//
// What is refused:
//

#[test]
fn refuses_what_a_formula_must_not_do() {
    use FormulaIssueCode::*;

    let expected = [
        // Functions which load, start, or build references, and those which fill several cells:
        ("=WEBSERVICE(\"https://example.org\")", FunctionNotAvailable, "WEBSERVICE"),
        ("=HYPERLINK(\"https://example.org\")", FunctionNotAvailable, "HYPERLINK"),
        ("=IMAGE(\"https://example.org\")", FunctionNotAvailable, "IMAGE"),
        ("=INDIRECT(\"A1\")", FunctionNotAvailable, "INDIRECT"),
        ("=OFFSET(A2,1,1)", FunctionNotAvailable, "OFFSET"),
        ("=CALL(\"a\",\"b\")", FunctionNotAvailable, "CALL"),
        ("=RAND()", FunctionNotAvailable, "RAND"),
        ("=FILTER(A2:A7,B2:B7>2)", FunctionNotAvailable, "FILTER"),
        ("=SEQUENCE(5)", FunctionNotAvailable, "SEQUENCE"),
        ("=LET(x,1,x+1)", FunctionNotAvailable, "LET"),
        ("=TEXT(B2,\"0.00\")", FunctionNotAvailable, "TEXT"),
        ("=REPT(\"a\",9)", FunctionNotAvailable, "REPT"),
        ("=SUM(B2,IF(TRUE,INDIRECT(\"A1\"),1))", FunctionNotAvailable, "INDIRECT"),
        // Names in other languages, and names nobody knows:
        ("=SUMME(B2,B3)", FunctionNotAvailable, "SUMME"),
        ("=ÄNDERN(2)", FunctionNotAvailable, "ÄNDERN"),
        ("=Zins*2", UnknownName, "Zins"),
        ("=Überschus*2", UnknownName, "Überschus"),
        ("=_xl_input_1_*2", UnknownName, "_xl_input_1_"),
        // Cells beyond the table:
        ("=A1+I2", OutsideTable, "I2"),
        ("=SUM(B2:B70)", OutsideTable, "B2:B70"),
        ("=Inputs!A1", OtherSheet, ""),
        ("=Table!A1", OtherSheet, ""),
        ("='My sheet'!A1", OtherSheet, ""),
        ("=[Other.xlsx]Sheet1!A1", SyntaxError, ""),
        // Ranges in the wrong place:
        ("=B2:B7", RangeNotAllowed, "="),
        ("=B2:B7*2", RangeNotAllowed, "*"),
        ("=ABS(B2:B7)", RangeNotAllowed, "ABS"),
        ("=ROUND(SUM(B2:B7),C2:C3)", RangeNotAllowed, "ROUND"),
        ("=SUMPRODUCT(ROUND(B2:B7,0))", RangeNotAllowed, "ROUND"),
        ("=SUMPRODUCT(--ISNUMBER(B2:B7))", RangeNotAllowed, "ISNUMBER"),
        ("=COUNTIF(B2*2,1)", RangeRequired, "COUNTIF"),
        ("=SUMIF(B2:B7,\">1\",C2:C6)", RangesDiffer, "SUMIF"),
        ("=COUNTIFS(B2:B7,1,C2:C3,1)", RangesDiffer, "COUNTIFS"),
        ("=XLOOKUP(\"Tea\",A2:A7,B2:C7)", LineRequired, "XLOOKUP"),
        ("=MATCH(1,B2:C7,0)", LineRequired, "MATCH"),
        ("=INDEX(B2:C7,1,0)", SeveralCells, ""),
        // Arguments:
        ("=ROUND(B2)", WrongArgumentCount, "ROUND"),
        ("=PI(1)", WrongArgumentCount, "PI"),
        ("=SUMIFS(B2:B7,C2:C7)", WrongArgumentCount, "SUMIFS"),
        ("=SUM(B2,,)", ArgumentMissing, "SUM"),
        // Texts which each language takes for another number:
        ("=\"1.5\"*2", DependsOnLanguage, "1.5"),
        ("=COUNTIF(B2:B7,\">1.5\")", DependsOnLanguage, ">1.5"),
        ("=COUNTIF(D2:D7,\">1/5/2026\")", DependsOnLanguage, ">1/5/2026"),
        // Other parts of the language:
        ("=SUM({1,2,3})", NotSupported, "{ }"),
        ("=@B2:B7", NotSupported, "@"),
        ("=B2#", NotSupported, "#"),
        ("=#REF!+1", NotSupported, "#REF!"),
    ];

    for (value, code, subject) in expected {
        let issue = issue_of(value);
        assert_eq!((issue.code, issue.subject.as_str(), issue.cell), (code, subject, Some(at(2, 8))), "{value}");
    }
}

#[test]
fn names_the_character_which_cannot_be_read() {
    let expected = [
        ("=SUM(B2;B3)", Some(8)),
        ("=B2 B3", Some(6)),
        ("=B2–B3", Some(6)),
        ("=Überschuss B3", Some(14)),
        ("=B2*C2€", Some(7)),
        ("=1.2.3", Some(6)),
        ("=\"abc", Some(5)),
        ("=B2+*B3", None),
        ("=B2+", None),
        ("==B2", None),
        ("=", None),
        ("=()", None),
    ];

    for (value, character) in expected {
        let issue = issue_of(value);
        assert_eq!((issue.code, issue.character), (FormulaIssueCode::SyntaxError, character), "{value}");
    }

    for (value, parenthesis) in [("=SUM(B2:B4", "("), ("=B2)", ")"), ("=B2)+(B3", ")"), ("=SUM(B2:B4)(", "(")] {
        let issue = issue_of(value);
        assert_eq!((issue.code, issue.subject.as_str()), (FormulaIssueCode::SyntaxError, parenthesis), "{value}");
    }
}

#[test]
fn refuses_what_is_too_large_for_excel() {
    let nested = |levels: usize| format!("={}1{}", "ABS(".repeat(levels), ")".repeat(levels));
    assert_eq!(result_of(&nested(64)).value, number(1.0));
    assert_eq!(issue_of(&nested(65)).code, FormulaIssueCode::NestedTooDeeply);
    assert_eq!(issue_of(&format!("=1{}", "+1".repeat(4_096))).code, FormulaIssueCode::FormulaTooLong);
    assert_eq!(result_of(&format!("=LEN(\"{}\")", "ä".repeat(255))).value, number(255.0));
    assert_eq!(issue_of(&format!("=LEN(\"{}\")", "a".repeat(256))).code, FormulaIssueCode::TextTooLong);
}

#[test]
fn names_the_formula_in_which_an_error_begins() {
    let rows = vec![
        vec![text("Value"), text("Result")],
        vec![number(0.0), formula("=1/A2")],
        vec![number(1.0), formula("=B2+1")],
        vec![number(2.0), formula("=SUM(B2:B3)")],
        vec![text("x"), formula("=A5*2")],
        vec![number(3.0), formula("=A6*2")],
    ];

    let response = compute_request(request(rows, Vec::new()));
    let issues: Vec<_> = response.issues.iter().map(|issue| (issue.cell, issue.code, issue.subject.as_str())).collect();
    assert_eq!(issues, [
        (Some(at(2, 2)), FormulaIssueCode::ResultIsError, "#DIV/0!"),
        (Some(at(5, 2)), FormulaIssueCode::ResultIsError, "#VALUE!"),
    ]);
    assert!(response.results.is_empty());
}

#[test]
fn refuses_ranges_of_different_sizes_within_an_expression() {
    for value in ["=SUMPRODUCT(B2:B7,C2:C4)", "=SUMPRODUCT((A2:A7=\"Tea\")*C2:C4)"] {
        assert_eq!(issue_of(value).code, FormulaIssueCode::ResultIsError, "{value}");
    }
}

#[test]
fn refuses_circles() {
    let circles = [
        (vec!["=B2"], vec![at(2, 2)]),
        (vec!["=SUM(B2:B3)", "=1"], vec![at(2, 2)]),
        (vec!["=B3", "=B4", "=B2+1"], vec![at(2, 2), at(3, 2), at(4, 2)]),
        (vec!["=1", "=IF(TRUE,B2,B4)", "=B3"], vec![at(3, 2), at(4, 2)]),
    ];

    for (formulas, cells) in circles {
        let mut rows = vec![vec![text("Value"), text("Result")]];
        rows.extend(formulas.iter().map(|value| vec![number(1.0), formula(value)]));
        let response = compute_request(request(rows, Vec::new()));
        assert_eq!(response.issues.len(), 1, "{formulas:?}");
        assert_eq!(response.issues[0].code, FormulaIssueCode::CircularReference);
        assert_eq!(response.issues[0].related_cells, cells);
    }

    // A circle through a whole column names only some of its cells:
    let table = column_of(5_000, |_| number(1.0), |row| format!("=B{}", if row == 5_001 { 2 } else { row + 1 }));
    let response = compute_request(request(table, Vec::new()));
    assert_eq!(response.issues.len(), 1);
    assert_eq!(response.issues[0].related_cells.len(), 10);
}

#[test]
fn position_functions_read_no_cell() {
    let rows = vec![
        vec![text("Value"), text("Result")],
        vec![number(1.0), formula("=ROW(B2)+ROWS(B2:B3)")],
        vec![number(1.0), formula("=COLUMN()+ROW()")],
    ];

    let response = compute_request(request(rows, Vec::new()));
    assert_eq!(response.issues, []);
    assert_eq!(response.results.into_iter().map(|result| result.value).collect::<Vec<_>>(), [number(4.0), number(5.0)]);
}

#[test]
fn refuses_decimals_of_a_range_within_a_text() {
    let issue = issue_of("=TEXTJOIN(\", \",TRUE,A2:B3)");
    assert_eq!((issue.code, issue.related_cells), (FormulaIssueCode::DecimalsInJoinedText, vec![at(2, 2)]));
    assert_eq!(result_of("=TEXTJOIN(\", \",TRUE,C2:C4)").value, text("3, 2, 5"));
    assert_eq!(result_of("=CONCAT(B2,B3)").value, text("1.12.5"));
}

//
// Hostile tables:
//

/// Checks that a table is refused quickly, and for the expected reason.
fn assert_refused(rows: Vec<Vec<CellValue>>, code: FormulaIssueCode) {
    let start = Instant::now();
    let response = compute_request(request(rows, Vec::new()));
    assert_eq!(response.issues.first().map(|issue| issue.code), Some(code));
    assert!(start.elapsed() < TIME_TO_REFUSE, "It took {:?}", start.elapsed());
}

#[test]
fn refuses_texts_which_grow_without_end() {
    let doubling = |formula_of: fn(usize) -> String| column_of(60, |_| text("abcdefgh"), move |row| if row == 2 { "=A2".to_string() } else { formula_of(row - 1) });
    assert_refused(doubling(|row| format!("=B{row}&B{row}")), FormulaIssueCode::TextGrowsTooLarge);
    assert_refused(doubling(|row| format!("=CONCAT(B{row},B{row})")), FormulaIssueCode::TextGrowsTooLarge);
    assert_refused(doubling(|row| format!("=REPLACE(B{row},1,0,B{row})")), FormulaIssueCode::TextGrowsTooLarge);
    assert_refused(doubling(|row| format!("=SUBSTITUTE(B{row},\"a\",B{row})")), FormulaIssueCode::TextGrowsTooLarge);
    assert_refused(doubling(|row| format!("=TEXTJOIN(B{row},TRUE,A2:A3)")), FormulaIssueCode::TextGrowsTooLarge);
    assert_refused(doubling(|row| format!("=IF(TRUE,B{row}&B{row},1)")), FormulaIssueCode::TextGrowsTooLarge);
}

#[test]
fn refuses_a_result_which_is_too_long_for_a_cell() {
    let table = column_of(4, |_| text(&"a".repeat(10_000)), |row| if row == 2 { "=CONCAT(A2:A5)".to_string() } else { "=1".to_string() });
    assert_refused(table, FormulaIssueCode::ResultTooLong);
}

#[test]
fn refuses_too_much_work() {
    let of = |rows: usize, value: &str| column_of(rows, |row| number(row as f64), |row| value.replace("{n}", &(rows + 1).to_string()).replace("{r}", &row.to_string()));
    assert_refused(of(12_000, "=SUM(A$2:A${n})+{r}"), FormulaIssueCode::TooMuchWork);
    assert_refused(of(5_000, "=NETWORKDAYS(1,20000)"), FormulaIssueCode::TooMuchWork);
    assert_refused(of(2_000, "=IRR(A$2:A${n})"), FormulaIssueCode::TooMuchWork);

    // Formulas which are long without reading much:
    let long = format!("=1{}", "+1".repeat(4_000));
    assert_refused(of(500, &long), FormulaIssueCode::TooMuchWork);
}

#[test]
fn refuses_searches_which_compare_every_character() {
    let pattern = "*a".repeat(120);
    let value = format!("=COUNTIF(A$2:A$101,\"{pattern}b\")");
    assert_refused(column_of(100, |_| text(&"a".repeat(30_000)), |_| value.clone()), FormulaIssueCode::TooMuchWork);
    assert_refused(column_of(100, |_| text(&"a".repeat(30_000)), |row| format!("=FIND(A{row}&\"b\",A{row}&A{row})")), FormulaIssueCode::TooMuchWork);
}

#[test]
fn ends_loops_of_functions_early() {
    let start = Instant::now();
    for value in [
        "=FACT(1E300)",
        "=COMBIN(1E15,1E14)",
        "=NETWORKDAYS(1,2900000)",
        "=NETWORKDAYS(2900000,1)",
        "=WORKDAY(1,2000000)",
        "=WORKDAY(2000000,-1900000)",
        "=CUMIPMT(0.1,1E9,1,1,1E9,0)",
        "=CUMPRINC(0.1,1E9,1,1,1E9,0)",
        "=DB(1,1,1E9,1E9)",
        "=CHAR(200)",
    ] {
        let issue = issue_of(value);
        assert_eq!((issue.code, issue.subject.as_str()), (FormulaIssueCode::ResultIsError, "#NUM!"), "{value}");
    }

    assert!(start.elapsed() < TIME_TO_REFUSE, "It took {:?}", start.elapsed());
}

/// A library which computes an argument twice takes twice as long with every level of nesting.
#[test]
fn computes_nested_functions_only_once() {
    const LEVELS: usize = 40;

    let start = Instant::now();
    let mut formulas = Vec::new();
    for function in FUNCTIONS {
        for count in (1..=6).filter(|count| function.accepts_argument_count(*count)) {
            for nested in 0..count {
                let mut value = "B2".to_string();
                for _ in 0..LEVELS {
                    let arguments: Vec<String> = (0..count)
                        .map(|index| match function.argument(index) {
                            _ if index == nested => value.clone(),
                            Some(functions::Argument::Range | functions::Argument::Position) => "B2:B4".to_string(),
                            Some(functions::Argument::CellPosition) => "B2".to_string(),
                            _ => "1".to_string(),
                        })
                        .collect();

                    value = format!("{}({})", function.name, arguments.join(","));
                }

                formulas.push(format!("={value}"));
            }
        }
    }

    // Most of them end in an error or are refused, which does not matter here:
    for part in formulas.chunks(20) {
        compute_request(request_with(part));
        for value in part {
            assert!(start.elapsed() < TIME_TO_REFUSE * 3, "{value} took too long");
        }
    }
}

#[test]
fn computes_long_formulas_without_overflowing_the_stack() {
    let expected = [
        (format!("={}1", "1+".repeat(4_000)), 4_001.0),
        (format!("={}1", "-".repeat(8_000)), 1.0),
        (format!("=1{}", "%".repeat(8_000)), 0.0),
        (format!("=SUM({}1)", "1,".repeat(254)), 255.0),
    ];

    for (value, result) in expected {
        assert_eq!(result_of(&value).value, number(result));
    }
}

//
// The route:
//

#[tokio::test(flavor = "multi_thread", worker_threads = 1)]
async fn answers_in_the_form_the_app_expects() {
    let request = serde_json::json!({
        "rows": [
            [{ "kind": "Text", "text": "Amount" }, { "kind": "Text", "text": "Result" }, { "kind": "Text", "text": "Text" }],
            [{ "kind": "Number", "number": 2.5 }, { "kind": "Formula", "text": "=A2*Rate" }, { "kind": "Formula", "text": "=IF(A2>1,\"high\",\"low\")" }],
            [{ "kind": "Boolean", "boolean": true }, { "kind": "Empty" }, { "kind": "Formula", "text": "=NOT(A3)" }],
        ],
        "inputs": [{ "name": "Rate", "value": { "kind": "Number", "number": 2.0 } }],
        "uses_decimal_comma": true,
    });

    let Json(response) = compute_formulas(Json(serde_json::from_value(request).unwrap())).await;
    assert_eq!(serde_json::to_value(response).unwrap(), serde_json::json!({
        "success": true,
        "message": "",
        "issues": [],
        "results": [
            { "cell": { "row": 2, "column": 2 }, "formula": "A2*Rate", "value": { "kind": "Number", "number": 5.0 } },
            { "cell": { "row": 2, "column": 3 }, "formula": "IF(A2>1,\"high\",\"low\")", "value": { "kind": "Text", "text": "high" } },
            { "cell": { "row": 3, "column": 3 }, "formula": "NOT(A3)", "value": { "kind": "Boolean", "boolean": false } },
        ],
        "input_names": ["Rate"],
    }));
}

#[tokio::test(flavor = "multi_thread", worker_threads = 1)]
async fn names_issues_in_the_form_the_app_expects() {
    let request = serde_json::json!({ "rows": [[{ "kind": "Formula", "text": "=SUM(A1;A1)" }]] });
    let Json(response) = compute_formulas(Json(serde_json::from_value(request).unwrap())).await;
    assert_eq!(serde_json::to_value(response).unwrap(), serde_json::json!({
        "success": true,
        "message": "",
        "issues": [{ "code": "SYNTAX_ERROR", "cell": { "row": 1, "column": 1 }, "subject": "", "character": 8, "related_cells": [] }],
        "results": [],
        "input_names": [],
    }));
}

#[tokio::test(flavor = "multi_thread", worker_threads = 1)]
async fn answers_with_a_failure_instead_of_an_empty_result() {
    let Json(response) = compute_formulas(Json(request(Vec::new(), vec![("Rate", formula("=1+1"))]))).await;
    assert!(!response.success);
    assert!(!response.message.is_empty());
}