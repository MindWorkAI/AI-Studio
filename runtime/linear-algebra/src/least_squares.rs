//! Finds the numbers which fit a system of equations best.

use faer::Mat;

use crate::matrix::{rounding_error, scale};
use crate::singular_values::Decomposition;
use crate::{Failure, InputError, Matrix};

/// The result of a least squares problem.
#[derive(Debug, Clone, PartialEq)]
pub struct LeastSquares {
    /// How many columns of the matrix are certainly independent of each other.
    pub rank: usize,

    /// The solution, or `None` when the columns of the matrix may depend on each other. Infinitely many solutions fit
    /// equally well then.
    pub solution: Option<LeastSquaresSolution>,
}

/// The only solution of a least squares problem.
#[derive(Debug, Clone, PartialEq)]
pub struct LeastSquaresSolution {
    /// One number for each column of the matrix.
    pub values: Vec<f64>,

    /// How far each number may be from the true one.
    pub errors: Vec<f64>,

    /// The length of `A x - b`, i.e., the square root of the smallest possible sum of squares.
    pub residual: f64,

    /// How far the length may be from the true one.
    pub residual_error: f64,
}

/// Finds the vector `x` for which `A x - b` is shortest, for a real matrix `A` and a real vector `b` with one entry per row.
pub fn least_squares(matrix: &Matrix, right_side: &Matrix, matrix_error: InputError, right_side_error: InputError) -> Result<LeastSquares, Failure> {
    if matrix.imaginary().is_some() || right_side.imaginary().is_some() {
        return Err(Failure::ComplexEntries);
    }

    let (rows, columns) = (matrix.rows(), matrix.columns());
    if (right_side.rows(), right_side.columns()) != (rows, 1) {
        return Err(Failure::WrongShape);
    }

    //
    // The columns often have different units, e.g., the powers of a variable. Bringing them to about the same length
    // changes nothing but the unit of the solution, and keeps the large ones from hiding the small ones:
    //
    let (exponent, right_exponent) = (matrix.exponent(), right_side.exponent());
    let mut entries = matrix.scaled_real(exponent);
    let factors: Vec<f64> = (0..columns).map(|column| {
        let length = entries.col(column).norm_l2();
        let factor = if length > 0.0 { 2f64.powi(-length.log2().floor() as i32) } else { 1.0 };
        entries.col_mut(column).iter_mut().for_each(|entry| *entry *= factor);
        factor
    }).collect();

    let units = (rows as f64 * factors.iter().map(|factor| factor * factor).sum::<f64>()).sqrt();
    let matrix_error = matrix_error.scaled(exponent).norm(entries.norm_l2(), units);
    let right_side = right_side.scaled_real(right_exponent);
    let right_norm = right_side.norm_l2();
    let right_error = right_side_error.scaled(right_exponent).norm(right_norm, (rows as f64).sqrt()) + rounding_error(rows, right_norm) + rounding_error(columns, right_norm);

    let Decomposition { left, right, values, error } = Decomposition::of(entries.clone(), matrix_error).ok_or(Failure::NotVerified)?;
    let rank = values.iter().filter(|value| **value > error).count();
    if rank < columns {
        return Ok(LeastSquares { rank, solution: None });
    }

    let parts = left.transpose() * &right_side;
    let scaled = Mat::from_fn(columns, 1, |row, _| (0..columns).map(|part| right[(row, part)] * parts[(part, 0)] / values[part]).sum::<f64>());
    let residual = (&entries * &scaled - &right_side).norm_l2();

    //
    // An error of `b` reaches the solution through the inverse of the matrix, and so does an error of `A` times the
    // solution. The latter also turns a part of the residual into the solution, through the inverse of `Aᵀ A`. The first
    // factor covers that the smallest singular value may be smaller in fact:
    //
    let smallest = values[columns - 1];
    let share = smallest / (smallest - error);
    let equation_error = right_error + error * scaled.norm_l2();
    let errors = (0..columns).map(|row| {
        let reach = |power: i32| (0..columns).map(|part| (right[(row, part)] / values[part].powi(power)).powi(2)).sum::<f64>().sqrt();
        share * (reach(1) * equation_error + share * reach(2) * error * (residual + equation_error))
    });

    let unit = |row: usize, value: f64| scale(value * factors[row], right_exponent - exponent);
    let solution = LeastSquaresSolution {
        errors: errors.enumerate().map(|(row, error)| unit(row, error)).collect(),
        values: (0..columns).map(|row| unit(row, scaled[(row, 0)])).collect(),
        residual: scale(residual, right_exponent),
        residual_error: scale(equation_error, right_exponent),
    };

    let is_finite = solution.values.iter().chain(&solution.errors).chain([&solution.residual, &solution.residual_error]).all(|value| value.is_finite());
    if is_finite { Ok(LeastSquares { rank, solution: Some(solution) }) } else { Err(Failure::OutOfRange) }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::test_matrices::{Numbers, complex, real};

    fn column(entries: &[f64]) -> Matrix {
        real(entries.len(), 1, |row, _| entries[row])
    }

    fn solve(matrix: &Matrix, right_side: &[f64]) -> LeastSquaresSolution {
        least_squares(matrix, &column(right_side), InputError::default(), InputError::default()).unwrap().solution.expect("The columns are independent of each other.")
    }

    /// The products of a matrix with whole numbers and a vector of them, which are not rounded.
    fn times(matrix: &Matrix, vector: &[f64]) -> Vec<f64> {
        matrix.real().chunks(matrix.columns()).map(|row| row.iter().zip(vector).map(|(entry, factor)| entry * factor).sum()).collect()
    }

    fn assert_errors_cover(found: &LeastSquaresSolution, truth: &[f64], what: &str) {
        for ((value, error), expected) in found.values.iter().zip(&found.errors).zip(truth) {
            assert!((value - expected).abs() <= *error, "{what}: {value} is off by {:e}, not by {error:e} at most.", (value - expected).abs());
        }
    }

    #[test]
    fn fits_a_line() {
        //
        // The line `3.5 + 1.4 x` through (1, 6), (2, 5), (3, 7), and (4, 10):
        //
        let found = solve(&real(4, 2, |row, column| if column == 0 { 1.0 } else { (row + 1) as f64 }), &[6.0, 5.0, 7.0, 10.0]);
        assert_errors_cover(&found, &[3.5, 1.4], "line");
        assert!(found.errors.iter().all(|error| *error < 1e-13), "{:?}", found.errors);
        assert!((found.residual - 4.2f64.sqrt()).abs() <= found.residual_error && found.residual_error < 1e-13);
    }

    #[test]
    fn never_says_that_a_wrong_digit_is_right() {
        //
        // `b = A x + r`, where `r` is perpendicular to all columns of `A`: the lower half of `A` is the negative of its
        // upper half, and both halves of `r` are equal.
        //
        let mut numbers = Numbers(1);
        for round in 0..500 {
            let columns = numbers.whole(1, 8) as usize;
            let half = columns + numbers.whole(0, 12) as usize;
            let units: Vec<f64> = (0..columns).map(|column| if round % 2 == 0 { 1.0 } else { 10f64.powi(2 * column as i32) }).collect();
            let upper = real(half, columns, |_, column| numbers.whole(-9, 9) * units[column]);
            let matrix = real(2 * half, columns, |row, column| if row < half { upper.real()[row * columns + column] } else { -upper.real()[(row - half) * columns + column] });
            let truth: Vec<f64> = (0..columns).map(|_| numbers.whole(-9, 9)).collect();
            let rest: Vec<f64> = (0..half).map(|_| if round % 3 == 0 { 0.0 } else { numbers.whole(-99, 99) }).collect();
            let right_side: Vec<f64> = times(&matrix, &truth).iter().enumerate().map(|(row, entry)| entry + rest[row % half]).collect();
            let found = least_squares(&matrix, &column(&right_side), InputError::default(), InputError::default()).unwrap();
            let Some(solution) = found.solution else {
                assert!(found.rank < columns);
                continue;
            };

            assert_errors_cover(&solution, &truth, &format!("{round}"));
            let length = (2.0 * rest.iter().map(|entry| entry * entry).sum::<f64>()).sqrt();
            assert!((solution.residual - length).abs() <= solution.residual_error, "{round}: {} instead of {length}, {:e}", solution.residual, solution.residual_error);
        }
    }

    #[test]
    fn fits_polynomials_whose_powers_differ_by_many_orders_of_magnitude() {
        for degree in 1..=11usize {
            let points = real(40, degree + 1, |row, column| ((row + 1) as f64).powi(column as i32));
            let truth: Vec<f64> = (0..=degree).map(|column| if column % 2 == 0 { 1.0 } else { -2.0 }).collect();
            let found = solve(&points, &times(&points, &truth));
            assert_errors_cover(&found, &truth, &format!("degree {degree}"));
            assert!(degree > 5 || found.errors.iter().all(|error| *error < 1e-4), "{degree}: {:?}", found.errors);
        }
    }

    #[test]
    fn counts_what_is_uncertain_about_the_entries() {
        let mut numbers = Numbers(2);
        for round in 0..100 {
            let matrix = real(12, 4, |_, column| numbers.whole(-9, 9) * [1.0, 1e3, 1.0, 1e-3][column]);
            let truth = [2.0, -3.0, 5.0, 7.0];
            let right_side = times(&matrix, &truth);
            let error = if round % 2 == 0 { InputError { relative: 1e-8, absolute: 0.0 } } else { InputError { relative: 0.0, absolute: 1e-9 } };
            let mut change = |entry: f64| entry + numbers.fraction() * (error.relative * entry.abs() + error.absolute);
            let given = real(12, 4, |row, column| change(matrix.real()[row * 4 + column]));
            let given_right_side: Vec<f64> = right_side.iter().map(|entry| change(*entry)).collect();
            let found = least_squares(&given, &column(&given_right_side), error, error).unwrap().solution.unwrap();
            assert_errors_cover(&found, &truth, &format!("{round}"));
        }
    }

    #[test]
    fn says_when_infinitely_many_solutions_fit() {
        let equal = least_squares(&real(5, 3, |row, column| (row * if column == 2 { 2 } else { column }) as f64 + 1.0), &column(&[1.0; 5]), InputError::default(), InputError::default()).unwrap();
        assert_eq!(equal, LeastSquares { rank: 2, solution: None });

        let too_few = least_squares(&real(2, 3, |row, column| (row + column * column) as f64), &column(&[1.0, 2.0]), InputError::default(), InputError::default()).unwrap();
        assert_eq!(too_few, LeastSquares { rank: 2, solution: None });

        let empty_column = least_squares(&real(3, 2, |row, column| (row * column) as f64), &column(&[1.0; 3]), InputError::default(), InputError::default()).unwrap();
        assert_eq!(empty_column, LeastSquares { rank: 1, solution: None });
    }

    #[test]
    fn takes_the_smallest_and_the_largest_numbers() {
        let matrix = |exponent: i32| real(3, 2, move |row, column| scale([[1.0, 2.0], [3.0, 4.0], [5.0, 7.0]][row][column], exponent));
        let expected = solve(&matrix(0), &[1.0, 2.0, 4.0]);
        for (left, right) in [(900, 900), (-900, -900), (500, -400), (-400, 500)] {
            let found = solve(&matrix(left), &[1.0, 2.0, 4.0].map(|entry| scale(entry, right)));
            assert_eq!(found.values, expected.values.iter().map(|value| scale(*value, right - left)).collect::<Vec<_>>());
            assert_eq!(found.residual, scale(expected.residual, right));
        }

        assert_eq!(solve(&matrix(0), &[0.0; 3]).values, [0.0; 2]);
        assert_eq!(least_squares(&matrix(-900), &column(&[1e200, 0.0, 0.0]), InputError::default(), InputError::default()), Err(Failure::OutOfRange));
    }

    #[test]
    fn refuses_what_does_not_fit_together() {
        let (none, matrix) = (InputError::default(), real(3, 2, |row, column| (row + column) as f64));
        assert_eq!(least_squares(&matrix, &column(&[1.0, 2.0]), none, none), Err(Failure::WrongShape));
        assert_eq!(least_squares(&matrix, &real(3, 2, |_, _| 1.0), none, none), Err(Failure::WrongShape));
        assert_eq!(least_squares(&matrix, &complex(3, 1, |_, _| (1.0, 1.0)), none, none), Err(Failure::ComplexEntries));
    }

    #[test]
    fn takes_a_thousand_columns() {
        let mut numbers = Numbers(3);
        let matrix = real(1_200, 1_000, |_, _| numbers.whole(-9, 9));
        let truth: Vec<f64> = (0..1_000).map(|_| numbers.whole(-9, 9)).collect();
        let found = solve(&matrix, &times(&matrix, &truth));
        assert_errors_cover(&found, &truth, "large");
        assert!(found.errors.iter().all(|error| *error < 1e-6), "{:?}", found.errors.iter().copied().fold(0.0, f64::max));
    }
}