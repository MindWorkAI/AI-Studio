//! Decomposes matrices and solves least squares, see the package `linear-algebra`.

use axum::body::Bytes;
use axum::http::header::CONTENT_TYPE;
use axum::response::IntoResponse;
use linear_algebra::{Condition, Eigenvalues, Failure, InputError, LeastSquares, Matrix, SingularValues};
use log::error;
use serde::{Deserialize, Serialize};
use tokio::sync::Semaphore;

/// The most entries a matrix may have, and the most rows of a square one, squared.
const MAX_ENTRIES: usize = MAX_ROWS * MAX_ROWS;

/// The most a computation may take, which is the product of the rows, the columns, and the smaller one of both.
const MAX_EFFORT: usize = MAX_ROWS * MAX_ROWS * MAX_ROWS;

/// The most rows of a square matrix. Its eigenvectors take 4 to 6 seconds on a fast computer and about 400 MB.
///
/// The app knows this limit as well, see `MAX_NUMERICAL_MATRIX_SIZE` in `MathLimits.cs`.
const MAX_ROWS: usize = 1_500;

/// Lets one computation run at a time, since nothing can interrupt it, and a small computer has no memory for two.
static COMPUTATION_SLOT: Semaphore = Semaphore::const_new(1);

/// What to compute, spelled as the app sends its enums.
#[derive(Debug, Clone, Copy, Deserialize)]
enum Operation {
    Eigenvalues,
    SingularValues,
    LeastSquares,
}

#[derive(Deserialize)]
struct LinearAlgebraRequest {
    operation: Operation,
    matrix: UncertainMatrix,

    /// The right side of the equations, for least squares only.
    right_side: Option<UncertainMatrix>,

    /// Whether the answer shall have the eigenvectors or singular vectors, too. They are far larger than everything else.
    #[serde(default)]
    with_vectors: bool,
}

/// A matrix, and how far its entries may be from the numbers they stand for.
#[derive(Deserialize)]
struct UncertainMatrix {
    rows: usize,
    columns: usize,

    /// The entries row by row.
    real: Vec<f64>,

    /// `None` when all entries are real.
    imaginary: Option<Vec<f64>>,

    /// Each entry may be off by this share of itself, in addition to its rounding.
    #[serde(default)]
    relative_error: f64,

    /// Each entry may be off by this as well.
    #[serde(default)]
    absolute_error: f64,
}

/// The entries of a matrix, row by row.
#[derive(Serialize)]
struct MatrixEntries {
    rows: usize,
    columns: usize,
    real: Vec<f64>,

    /// `None` when all entries are real.
    imaginary: Option<Vec<f64>>,
}

/// The result of the operation, or why there is none.
#[derive(Default, Serialize)]
struct LinearAlgebraResponse {
    success: bool,

    /// What went wrong, for the log.
    message: String,

    /// Why the matrix has no result, although nothing went wrong.
    failure: FailureCode,

    eigenvalues: Option<EigenvaluesAnswer>,
    singular_values: Option<SingularValuesAnswer>,
    least_squares: Option<LeastSquaresAnswer>,
}

/// Why a matrix has no result. The app words the answer for the model.
#[derive(Default, Serialize)]
#[serde(rename_all = "SCREAMING_SNAKE_CASE")]
enum FailureCode {
    /// The matrix has a result, or something went wrong.
    #[default]
    None,

    /// No way led to a result which passed its check.
    NotVerified,

    /// The result has numbers which are too large.
    OutOfRange,
}

/// The eigenvalues, see [`Eigenvalues`]. An error is `None` when nobody can tell.
#[derive(Serialize)]
struct EigenvaluesAnswer {
    real: Vec<f64>,
    imaginary: Vec<f64>,
    errors: Vec<Option<f64>>,
    groups: Vec<Vec<usize>>,
    vectors: Option<MatrixEntries>,
    vector_errors: Vec<Option<f64>>,
}

/// The singular value decomposition, see [`SingularValues`].
#[derive(Serialize)]
struct SingularValuesAnswer {
    values: Vec<f64>,
    error: f64,
    rank: usize,
    groups: Vec<Vec<usize>>,

    /// `None` when all entries may be zero.
    condition: Option<ConditionAnswer>,
    left: Option<MatrixEntries>,
    right: Option<MatrixEntries>,
    vector_errors: Vec<Option<f64>>,
}

/// The condition number, see [`Condition`].
#[derive(Serialize)]
struct ConditionAnswer {
    /// The condition number, or the least it can be when its error is `None`.
    value: f64,
    error: Option<f64>,
}

/// The result of a least squares problem, see [`LeastSquares`].
#[derive(Serialize)]
struct LeastSquaresAnswer {
    rank: usize,
    solution: Option<SolutionAnswer>,
}

#[derive(Serialize)]
struct SolutionAnswer {
    values: Vec<f64>,
    errors: Vec<f64>,
    residual: f64,
    residual_error: f64,
}

/// Computes what the request asks for.
///
/// A matrix can take up more than 100 MB of JSON, so even reading the request and writing the answer runs on the
/// blocking pool.
pub async fn compute(body: Bytes) -> impl IntoResponse {
    let slot = COMPUTATION_SLOT.acquire().await;
    let work = tokio::task::spawn_blocking(move || {
        //
        // When the app gives up on a request, its computation still goes on. The next one has to wait for it:
        //
        let _slot = slot;
        let response = answer(body).unwrap_or_else(|message| {
            error!(Source = "Mathematics"; "Could not compute with a matrix: {message}");
            LinearAlgebraResponse { message, ..LinearAlgebraResponse::default() }
        });

        serde_json::to_vec(&response).map_err(|error| error.to_string())
    });

    let json = work.await.map_err(|error| error.to_string()).flatten().unwrap_or_else(|message| {
        error!(Source = "Mathematics"; "The computation with a matrix was aborted: {message}");
        serde_json::json!({ "success": false, "message": message }).to_string().into_bytes()
    });

    ([(CONTENT_TYPE, "application/json")], json)
}

fn answer(body: Bytes) -> Result<LinearAlgebraResponse, String> {
    let request: LinearAlgebraRequest = serde_json::from_slice(&body).map_err(|error| format!("The request cannot be read: {error}"))?;
    drop(body);

    let (matrix, matrix_error) = request.matrix.read()?;
    let mut response = LinearAlgebraResponse { success: true, ..LinearAlgebraResponse::default() };
    let failure = match request.operation {
        Operation::Eigenvalues => linear_algebra::eigenvalues(&matrix, matrix_error)
            .map(|found| response.eigenvalues = Some(EigenvaluesAnswer::new(found, request.with_vectors))),
        Operation::SingularValues => linear_algebra::singular_values(&matrix, matrix_error)
            .map(|found| response.singular_values = Some(SingularValuesAnswer::new(found, request.with_vectors))),
        Operation::LeastSquares => {
            let (right_side, right_side_error) = request.right_side.ok_or("The right side of the equations is missing.")?.read()?;
            linear_algebra::least_squares(&matrix, &right_side, matrix_error, right_side_error).map(|found| response.least_squares = Some(found.into()))
        },
    }.err();

    response.failure = match failure {
        None => FailureCode::None,
        Some(Failure::NotVerified) => FailureCode::NotVerified,
        Some(Failure::OutOfRange) => FailureCode::OutOfRange,
        Some(Failure::WrongShape) => return Err(format!("A matrix with {} rows and {} columns does not fit {:?}.", matrix.rows(), matrix.columns(), request.operation)),
        Some(Failure::ComplexEntries) => return Err(format!("{:?} takes real entries only.", request.operation)),
    };

    Ok(response)
}

impl UncertainMatrix {
    /// Checks the matrix. The app checked it already, so anything wrong here is a mistake of ours.
    fn read(self) -> Result<(Matrix, InputError), String> {
        let Self { rows, columns, real, imaginary, relative_error, absolute_error } = self;
        let entries = rows.saturating_mul(columns);
        if entries > MAX_ENTRIES || entries.saturating_mul(rows.min(columns)) > MAX_EFFORT {
            return Err(format!("A matrix with {rows} rows and {columns} columns is too large."));
        }

        let error = InputError { relative: relative_error, absolute: absolute_error };
        if ![error.relative, error.absolute].iter().all(|error| error.is_finite() && *error >= 0.0) {
            return Err(format!("{error:?} is no error of a matrix."));
        }

        let count = real.len();
        let matrix = Matrix::new(rows, columns, real, imaginary).ok_or_else(|| format!("{count} entries are no matrix with {rows} rows and {columns} columns."))?;
        Ok((matrix, error))
    }
}

impl From<Matrix> for MatrixEntries {
    fn from(matrix: Matrix) -> Self {
        let (rows, columns) = (matrix.rows(), matrix.columns());
        let (real, imaginary) = matrix.into_parts();
        Self { rows, columns, real, imaginary }
    }
}

impl EigenvaluesAnswer {
    fn new(found: Eigenvalues, with_vectors: bool) -> Self {
        let (real, imaginary) = found.values.into_iter().map(|value| (value.real, value.imaginary)).unzip();
        Self { real, imaginary, errors: found.value_errors, groups: found.groups, vectors: with_vectors.then(|| found.vectors.into()), vector_errors: found.vector_errors }
    }
}

impl SingularValuesAnswer {
    fn new(found: SingularValues, with_vectors: bool) -> Self {
        let condition = found.condition().map(|condition| match condition {
            Condition::Known { value, error } => ConditionAnswer { value, error: Some(error) },
            Condition::AtLeast(value) => ConditionAnswer { value, error: None },
        });

        let (left, right) = if with_vectors { (Some(found.left.into()), Some(found.right.into())) } else { (None, None) };
        Self { values: found.values, error: found.value_error, rank: found.rank, groups: found.groups, condition, left, right, vector_errors: found.vector_errors }
    }
}

impl From<LeastSquares> for LeastSquaresAnswer {
    fn from(found: LeastSquares) -> Self {
        let solution = found.solution.map(|solution| SolutionAnswer {
            values: solution.values,
            errors: solution.errors,
            residual: solution.residual,
            residual_error: solution.residual_error,
        });

        Self { rank: found.rank, solution }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use axum::body::to_bytes;
    use serde_json::{Value, json};

    async fn send(request: Value) -> Value {
        send_body(request.to_string()).await
    }

    async fn send_body(body: String) -> Value {
        let response = compute(body.into()).await.into_response();
        assert_eq!(response.headers()[CONTENT_TYPE], "application/json");
        serde_json::from_slice(&to_bytes(response.into_body(), usize::MAX).await.unwrap()).unwrap()
    }

    fn numbers(value: &Value) -> Vec<f64> {
        value.as_array().unwrap().iter().map(|number| number.as_f64().unwrap()).collect()
    }

    #[tokio::test]
    async fn returns_eigenvalues() {
        let mut request = json!({ "operation": "Eigenvalues", "matrix": { "rows": 2, "columns": 2, "real": [0, -1, 1, 0] } });
        let answer = send(request.clone()).await;
        assert_eq!((&answer["success"], &answer["failure"], &answer["eigenvalues"]["vectors"]), (&json!(true), &json!("NONE"), &Value::Null));
        assert_eq!(numbers(&answer["eigenvalues"]["imaginary"]).iter().map(|value| value.round()).collect::<Vec<_>>(), [-1.0, 1.0]);
        assert!(numbers(&answer["eigenvalues"]["errors"]).iter().all(|error| (1e-17..1e-14).contains(error)));

        request["with_vectors"] = json!(true);
        let vectors = &send(request).await["eigenvalues"]["vectors"];
        assert_eq!((&vectors["rows"], &vectors["columns"]), (&json!(2), &json!(2)));
        assert_eq!((numbers(&vectors["real"]).len(), numbers(&vectors["imaginary"]).len()), (4, 4));
    }

    #[tokio::test]
    async fn returns_singular_values_and_the_condition_number() {
        let request = |second: f64| json!({ "operation": "SingularValues", "with_vectors": true, "matrix": { "rows": 3, "columns": 2, "real": [4, 0, 0, second, 0, 0] } });
        let regular = &send(request(-2.0)).await["singular_values"];
        assert_eq!((&regular["values"], &regular["rank"], &regular["condition"]["value"]), (&json!([4.0, 2.0]), &json!(2), &json!(2.0)));
        assert_eq!((&regular["left"]["rows"], &regular["right"]["rows"]), (&json!(3), &json!(2)));
        assert!(regular["condition"]["error"].as_f64().unwrap() < 1e-14);

        let singular = &send(request(0.0)).await["singular_values"];
        assert_eq!((&singular["rank"], &singular["condition"]["error"]), (&json!(1), &Value::Null));
        assert!(singular["condition"]["value"].as_f64().unwrap() > 1e14);
    }

    #[tokio::test]
    async fn returns_least_squares() {
        let request = |second: [i32; 3]| json!({
            "operation": "LeastSquares",
            "matrix": { "rows": 3, "columns": 2, "real": [1, second[0], 1, second[1], 1, second[2]] },
            "right_side": { "rows": 3, "columns": 1, "real": [1, 3, 5], "absolute_error": 0.01 },
        });

        let line = &send(request([0, 1, 2])).await["least_squares"];
        assert_eq!(numbers(&line["solution"]["values"]).iter().map(|value| value.round()).collect::<Vec<_>>(), [1.0, 2.0]);
        assert!(numbers(&line["solution"]["errors"]).iter().all(|error| (0.005..0.05).contains(error)), "The error of the right side counts.");

        let equal = &send(request([1, 1, 1])).await["least_squares"];
        assert_eq!((&equal["rank"], &equal["solution"]), (&json!(1), &Value::Null));
    }

    #[tokio::test]
    async fn says_when_there_is_no_result() {
        let answer = send(json!({ "operation": "Eigenvalues", "matrix": { "rows": 2, "columns": 2, "real": [1.7e308, 1.7e308, 1.7e308, 1.7e308] } })).await;
        assert_eq!((&answer["success"], &answer["failure"], &answer["eigenvalues"]), (&json!(true), &json!("OUT_OF_RANGE"), &Value::Null));
    }

    #[tokio::test]
    async fn refuses_what_the_app_never_sends() {
        for (request, message) in [
            (json!({ "operation": "Eigenvalues" }), "cannot be read"),
            (json!({ "operation": "Eigenvalues", "matrix": { "rows": 2, "columns": 2, "real": [1, 2, 3] } }), "3 entries are no matrix"),
            (json!({ "operation": "Eigenvalues", "matrix": { "rows": 1, "columns": 2, "real": [1, 2] } }), "does not fit Eigenvalues"),
            (json!({ "operation": "Eigenvalues", "matrix": { "rows": 1, "columns": 1, "real": [1], "relative_error": -1 } }), "no error of a matrix"),
            (json!({ "operation": "SingularValues", "matrix": { "rows": 1, "columns": 1, "real": [1], "imaginary": [1] } }), "real entries only"),
            (json!({ "operation": "SingularValues", "matrix": { "rows": 1501, "columns": 1501, "real": [] } }), "too large"),
            (json!({ "operation": "SingularValues", "matrix": { "rows": usize::MAX, "columns": 2, "real": [] } }), "too large"),
            (json!({ "operation": "LeastSquares", "matrix": { "rows": 1, "columns": 1, "real": [1] } }), "right side"),
        ] {
            let answer = send(request).await;
            assert_eq!(answer["success"], json!(false));
            assert!(answer["message"].as_str().unwrap().contains(message), "{answer}");
        }
    }

    /// Without the feature `float_roundtrip` of `serde_json`, every eighth number would come in with another last digit.
    #[test]
    fn reads_every_number_exactly() {
        let mut state = 1u64;
        let numbers: Vec<f64> = (0..20_000).map(|_| {
            state = state.wrapping_mul(6_364_136_223_846_793_005).wrapping_add(1_442_695_040_888_963_407);
            (state >> 11) as f64 / (1u64 << 40) as f64
        }).collect();

        let read: Vec<f64> = serde_json::from_slice(&serde_json::to_vec(&numbers).unwrap()).unwrap();
        assert!(numbers.iter().eq(&read));
    }

    /// Two large requests at once: the second one waits, and the runtime stays free for other calls meanwhile.
    #[tokio::test(flavor = "multi_thread", worker_threads = 1)]
    async fn computes_one_matrix_at_a_time_without_blocking_the_runtime() {
        let size = 400;
        let entries: Vec<f64> = (0..size * size).map(|entry| ((entry * entry) % 1_009) as f64).collect();
        let body = json!({ "operation": "Eigenvalues", "matrix": { "rows": size, "columns": size, "real": entries } }).to_string();
        let requests: Vec<_> = (0..2).map(|_| tokio::spawn(send_body(body.clone()))).collect();
        tokio::time::sleep(std::time::Duration::from_millis(20)).await;
        assert_eq!(COMPUTATION_SLOT.available_permits(), 0);

        let probe = std::time::Instant::now();
        tokio::spawn(async {}).await.unwrap();
        assert!(probe.elapsed() < std::time::Duration::from_millis(50), "{:?}", probe.elapsed());

        for request in requests {
            assert_eq!(numbers(&request.await.unwrap()["eigenvalues"]["real"]).len(), size);
        }
    }
}