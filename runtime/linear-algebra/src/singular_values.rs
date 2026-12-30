//! The singular value decomposition of a matrix, and what follows from it.

use faer::dyn_stack::{MemBuffer, MemStack};
use faer::linalg::svd::{ComputeSvdVectors, SvdParams, svd, svd_scratch};
use faer::{Auto, Col, Mat, Par, Spec};

use crate::matrix::{first_significant, rounding_error, scale};
use crate::{Failure, InputError, Matrix};

/// How far a decomposition may be from its matrix at most, as a share of the size of the matrix, and its singular
/// vectors from being perpendicular to each other. The right ones stay below 1e-13, even for 1,500 rows.
const MAX_RESIDUAL: f64 = 1e-12;

/// The singular value decomposition `U Σ Vᵀ` of a matrix.
#[derive(Debug, Clone, PartialEq)]
pub struct SingularValues {
    /// The singular values, the largest one first. There are as many as the smaller side of the matrix has entries.
    pub values: Vec<f64>,

    /// How far each singular value may be from the true one.
    pub value_error: f64,

    /// How many singular values are certainly larger than zero.
    pub rank: usize,

    /// The positions of the singular values which are too close to each other to tell them apart. They may be equal in
    /// fact. Only the space which the singular vectors of such a group span together means something, not the single ones.
    pub groups: Vec<Vec<usize>>,

    /// The left singular vectors as the columns of `U`, in the order of the singular values. Each has the length 1.
    pub left: Matrix,

    /// The right singular vectors as the columns of `V`. Each has the length 1, and its first entry which is not small
    /// is positive.
    pub right: Matrix,

    /// How far the two singular vectors of each singular value may be from the true ones, as the length of the
    /// difference, or `None` when they are not determined.
    pub vector_errors: Vec<Option<f64>>,
}

/// The condition number of a matrix: by how much more its result may change than its input, both as shares.
#[derive(Debug, Clone, Copy, PartialEq)]
pub enum Condition {
    /// The condition number, and how far it may be from the true one.
    Known { value: f64, error: f64 },

    /// The smallest singular value may as well be zero, so all we know is that the condition number is no smaller than this.
    AtLeast(f64),
}

impl SingularValues {
    /// The condition number: the largest singular value divided by the smallest one. Returns `None` for a matrix which may be zero.
    pub fn condition(&self) -> Option<Condition> {
        let (largest, smallest, error) = (self.values[0], self.values[self.values.len() - 1], self.value_error);
        if largest <= error {
            return None;
        }

        let least = (largest - error) / (smallest + error);
        Some(if smallest > error {
            let value = largest / smallest;
            Condition::Known { value, error: ((largest + error) / (smallest - error) - value).max(value - least) }
        } else {
            Condition::AtLeast(least)
        })
    }
}

/// Computes the singular value decomposition of a real matrix.
///
/// The result passed a check: its product is the matrix again, up to the rounding of the last digits, and its singular
/// vectors are perpendicular to each other.
pub fn singular_values(matrix: &Matrix, input_error: InputError) -> Result<SingularValues, Failure> {
    if matrix.imaginary().is_some() {
        return Err(Failure::ComplexEntries);
    }

    let exponent = matrix.exponent();
    let entries = matrix.scaled_real(exponent);
    let units = (matrix.rows() as f64 * matrix.columns() as f64).sqrt();
    let input = input_error.scaled(exponent).norm(entries.norm_l2(), units);
    let Decomposition { left, right, values, error } = Decomposition::of(entries, input).ok_or(Failure::NotVerified)?;

    let count = values.len();
    let is_square = left.nrows() == right.nrows();
    let mut groups: Vec<Vec<usize>> = Vec::new();
    for position in 0..count {
        match groups.last_mut() {
            Some(group) if values[group[group.len() - 1]] - values[position] <= 2.0 * error => group.push(position),
            _ => groups.push(vec![position]),
        }
    }

    let vector_errors = groups.iter().flat_map(|group| {
        let position = group[0];
        let before = position.checked_sub(1).map_or(f64::INFINITY, |before| values[before] - values[position]);
        let after = values.get(position + 1).map_or(f64::INFINITY, |after| values[position] - after);

        //
        // The vectors which the longer side of the matrix leaves out belong to zero:
        //
        let gap = before.min(after).min(if is_square { f64::INFINITY } else { values[position] }) - error;

        //
        // The theorem of Wedin bounds the angles of both vectors together:
        //
        let known = (group.len() == 1 && gap > error).then_some(2.0 * error / gap);
        std::iter::repeat_n(known, group.len())
    }).collect();

    let signs: Vec<f64> = (0..count).map(|column| {
        let vector: Vec<f64> = right.col(column).iter().copied().collect();
        first_significant(&vector, |entry| entry.abs()).map_or(1.0, |entry| entry.signum())
    }).collect();

    let ordered = |vectors: &Mat<f64>| {
        let entries = (0..vectors.nrows() * count).map(|entry| vectors[(entry / count, entry % count)] * signs[entry % count]).collect();
        Matrix::new(vectors.nrows(), count, entries, None).ok_or(Failure::NotVerified)
    };

    let result = SingularValues {
        rank: values.iter().filter(|value| **value > error).count(),
        values: values.iter().map(|value| scale(*value, exponent)).collect(),
        value_error: scale(error, exponent),
        groups: groups.into_iter().filter(|group| group.len() > 1).collect(),
        left: ordered(&left)?,
        right: ordered(&right)?,
        vector_errors,
    };

    if result.values[0].is_finite() && result.value_error.is_finite() { Ok(result) } else { Err(Failure::OutOfRange) }
}

/// A decomposition which passed its check.
pub(crate) struct Decomposition {
    pub(crate) left: Mat<f64>,
    pub(crate) right: Mat<f64>,

    /// The singular values, the largest one first.
    pub(crate) values: Vec<f64>,

    /// How far each singular value may be from the true one, which also is the size of all errors of the matrix.
    pub(crate) error: f64,
}

impl Decomposition {
    /// Decomposes a matrix whose entries are neither extremely large nor small, given the norm of what may be wrong about them.
    pub(crate) fn of(entries: Mat<f64>, input: f64) -> Option<Self> {
        let (rows, columns) = (entries.nrows(), entries.ncols());
        let count = rows.min(columns);

        //
        // For matrices with 128 rows and more, `faer` divides the problem into smaller ones, which returns wrong results
        // when many singular values are equal (faer-rs#283, faer-rs#285). The QR algorithm it uses for the small ones was
        // right for all of our matrices, and takes no longer:
        //
        let mut params = <SvdParams as Auto<f64>>::auto();
        params.recursion_threshold = usize::MAX;
        let params: Spec<SvdParams, f64> = params.into();

        let (mut left, mut right, mut values) = (Mat::zeros(rows, count), Mat::zeros(columns, count), Col::<f64>::zeros(count));
        let mut memory = MemBuffer::new(svd_scratch::<f64>(rows, columns, ComputeSvdVectors::Thin, ComputeSvdVectors::Thin, Par::Seq, params));
        svd(entries.as_ref(), values.as_mut().as_diagonal_mut(), Some(left.as_mut()), Some(right.as_mut()), Par::Seq, MemStack::new(&mut memory), params).ok()?;

        //
        // Thousands of rotations stretch the vectors a little:
        //
        for vectors in [&mut left, &mut right] {
            for column in 0..count {
                let length = vectors.col(column).norm_l2();
                vectors.col_mut(column).iter_mut().for_each(|entry| *entry /= length);
            }
        }

        let values: Vec<f64> = values.iter().copied().collect();
        let is_ordered = values.iter().all(|value| *value >= 0.0) && values.is_sorted_by(|left, right| left >= right);
        let norm = entries.norm_l2();
        let mut product = left.clone();
        for (column, value) in values.iter().enumerate() {
            product.col_mut(column).iter_mut().for_each(|entry| *entry *= value);
        }

        let residual = stretch(product * right.transpose() - &entries);
        let off = [&left, &right].map(|vectors| stretch(vectors.transpose() * vectors - Mat::<f64>::identity(count, count))).iter().sum::<f64>();
        let is_right = is_ordered && residual <= MAX_RESIDUAL * norm && off <= MAX_RESIDUAL;
        is_right.then(|| {
            let error = residual + off * values[0] + rounding_error(rows.max(columns), norm) + input;
            Self { left, right, values, error }
        })
    }
}

/// By how much a matrix stretches a vector at most, or a little more. This is its largest singular value.
///
/// The norm of a matrix `M` is an upper bound as well. For errors without any pattern, though, it is √n times as large,
/// while the square root of the norm of `Mᵀ M` only is about ∜n times as large.
fn stretch(matrix: Mat<f64>) -> f64 {
    let product = if matrix.nrows() < matrix.ncols() { &matrix * matrix.transpose() } else { matrix.transpose() * &matrix };
    product.norm_l2().sqrt()
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::test_matrices::{Numbers, complex, real};

    /// Decomposes a matrix, and checks the result against the original matrix.
    fn solve(matrix: &Matrix) -> SingularValues {
        let found = singular_values(matrix, InputError::default()).expect("Every real matrix has singular values.");
        let (rows, columns, count) = (matrix.rows(), matrix.columns(), found.values.len());
        assert_eq!((count, found.left.rows(), found.right.rows()), (rows.min(columns), rows, columns));
        assert!(found.values.is_sorted_by(|left, right| left >= right) && found.values[count - 1] >= 0.0);

        let size = matrix.real().iter().fold(0.0, |sum: f64, entry| sum.hypot(*entry));
        for row in 0..rows.min(50) {
            for column in 0..columns.min(50) {
                let product: f64 = (0..count).map(|part| found.left.real()[row * count + part] * found.values[part] * found.right.real()[column * count + part]).sum();
                assert!((product - matrix.real()[row * columns + column]).abs() <= 1e-12 * size, "{rows} x {columns}");
            }
        }

        found
    }

    fn condition(matrix: &Matrix) -> Condition {
        solve(matrix).condition().expect("The matrix is not zero.")
    }

    fn hilbert(size: usize) -> Matrix {
        real(size, size, |row, column| 1.0 / (row + column + 1) as f64)
    }

    #[test]
    fn finds_known_singular_values() {
        let found = solve(&real(2, 3, |row, column| [[3.0, 2.0, 2.0], [2.0, 3.0, -2.0]][row][column]));
        assert!((found.values[0] - 5.0).abs() <= found.value_error && (found.values[1] - 3.0).abs() <= found.value_error);
        assert!(found.value_error < 1e-14 && found.rank == 2 && found.groups.is_empty());

        let half = 0.5f64.sqrt();
        for (row, expected) in [half, half, 0.0].into_iter().enumerate() {
            assert!((found.right.real()[row * 2] - expected).abs() <= found.vector_errors[0].unwrap(), "{:?}", found.right);
        }
    }

    #[test]
    fn finds_what_other_algorithms_get_wrong() {
        let mut numbers = Numbers(1);

        //
        // Many algorithms lose singular values when rows are equal, or when half of them are zero. The sum of their
        // squares is the sum of the squares of all entries:
        //
        for round in 0..200 {
            let (rows, columns) = (numbers.whole(1, 40) as usize, numbers.whole(1, 40) as usize);
            let row: Vec<f64> = (0..columns).map(|_| numbers.whole(-5, 5)).collect();
            let matrix = if round % 2 == 0 { real(rows, columns, |_, column| row[column]) } else { real(rows, columns, |row, column| if row % 2 == 0 && column % 3 == 0 { numbers.whole(-5, 5) } else { 0.0 }) };
            let found = solve(&matrix);
            let squares: f64 = matrix.real().iter().map(|entry| entry * entry).sum();
            assert!((found.values.iter().map(|value| value * value).sum::<f64>() - squares).abs() <= 1e-12 * squares);
            if round % 2 == 0 {
                assert_eq!(found.rank, (squares > 0.0) as usize, "{matrix:?}");
            }
        }
    }

    #[test]
    fn finds_the_rank_of_a_matrix_with_many_equal_singular_values() {
        //
        // 64 singular values of this matrix are one and 64 are zero, for which the default algorithm of `faer` fails:
        //
        let half = 0.5f64.sqrt();
        let found = solve(&real(128, 128, |row, column| if row / 2 == column / 2 { half * half } else { 0.0 }));
        assert_eq!(found.rank, 64);
        assert_eq!(found.groups, [(0..64).collect::<Vec<_>>(), (64..128).collect()]);
        assert!(found.vector_errors.iter().all(Option::is_none));
        assert!(matches!(found.condition(), Some(Condition::AtLeast(least)) if least > 1e12));
    }

    #[test]
    fn knows_the_condition_number_of_hilbert_matrices() {
        for (size, expected) in [(2, 19.281_470_067_903_97), (4, 15_513.738_738_932_587), (6, 14_951_058.642_254_665), (8, 15_257_575_538.060_041), (10, 1.602_441_699_254_171_5e13)] {
            match condition(&hilbert(size)) {
                Condition::Known { value, error } => assert!((value - expected).abs() <= error && error < value * expected * 1e-14, "{size}: {value:e} is off by {:e}, not by {error:e} at most.", (value - expected).abs()),
                Condition::AtLeast(least) => panic!("{size}: {least:e}"),
            }
        }

        //
        // The true value is 1.6776e16, more than floating-point numbers can tell from a singular matrix:
        //
        assert!(matches!(condition(&hilbert(12)), Condition::AtLeast(least) if (1e13..1.7e16).contains(&least)));
    }

    #[test]
    fn says_how_far_singular_vectors_are_off() {
        //
        // A diagonal matrix with small changes everywhere else, compared with the diagonal matrix itself:
        //
        let mut numbers = Numbers(3);
        for (rows, columns) in [(5, 5), (8, 5), (5, 8)] {
            let given = real(rows, columns, |row, column| if row == column { 10.0 - 2.0 * row as f64 } else { 0.0 } + 1e-6 * numbers.fraction());
            let found = singular_values(&given, InputError { relative: 0.0, absolute: 1e-6 }).unwrap();
            for part in 0..5 {
                let error = found.vector_errors[part].expect("All singular values differ.");
                for vectors in [&found.left, &found.right] {
                    let distance = (0..vectors.rows()).map(|row| (vectors.real()[row * 5 + part] - (row == part) as u8 as f64).powi(2)).sum::<f64>().sqrt();
                    assert!(distance <= error && error < 1e-4, "{rows} x {columns}, {part}: {distance:e}, {error:e}");
                }

                assert!((found.values[part] - (10.0 - 2.0 * part as f64)).abs() <= found.value_error);
            }
        }
    }

    #[test]
    fn takes_the_smallest_and_the_largest_matrices() {
        let zero = solve(&real(2, 3, |_, _| 0.0));
        assert_eq!((zero.values.as_slice(), zero.rank, zero.condition()), (&[0.0, 0.0][..], 0, None));
        assert!(matches!(condition(&real(1, 1, |_, _| -3.0)), Condition::Known { value: 1.0, error } if error < 1e-15));

        let mut numbers = Numbers(4);
        for (rows, columns) in [(1_000, 1_000), (4_000, 60), (3, 5_000)] {
            let found = solve(&real(rows, columns, |_, _| numbers.fraction()));
            assert_eq!(found.rank, rows.min(columns));
            assert!(found.value_error < 1e-12 * found.values[0], "{:e}", found.value_error);
        }

        for exponent in [-1_000, 1_000] {
            let expected = solve(&hilbert(3));
            let found = singular_values(&real(3, 3, |row, column| scale(hilbert(3).real()[row * 3 + column], exponent)), InputError::default()).unwrap();
            assert_eq!(found.values, expected.values.iter().map(|value| scale(*value, exponent)).collect::<Vec<_>>());
            assert_eq!(found.condition(), expected.condition());
        }

        assert_eq!(singular_values(&real(3, 3, |_, _| f64::MAX), InputError::default()), Err(Failure::OutOfRange));
        assert_eq!(singular_values(&complex(1, 1, |_, _| (0.0, 1.0)), InputError::default()), Err(Failure::ComplexEntries));
    }
}