//! The eigenvalues and eigenvectors of a square matrix.

use std::cmp::Ordering;
use std::collections::{BTreeMap, HashMap};

use faer::linalg::solvers::{Eigen, Solve};
use faer::{Mat, MatRef, Side, c64};

use crate::balancing::BalancedMatrix;
use crate::matrix::{first_significant, rounding_error, scale};
use crate::{ComplexNumber, Failure, InputError, Matrix};

/// How far `A v` may be from `λ v` at most, as a share of the size of the matrix `A`, for an eigenvector `v` of length 1.
///
/// The right ones stay below 1e-14, even for 1,500 rows. The wrong ones `faer` returns for some matrices miss it by
/// orders of magnitude.
const MAX_RESIDUAL: f64 = 1e-13;

/// Two eigenvalues whose real parts are as close as this share of the largest one count as equal when they are sorted,
/// so that two conjugates stay next to each other.
const SAME_REAL_PART: f64 = 1e-9;

/// How much a matrix changes to pull equal eigenvalues apart, in units of the rounding of its size.
///
/// It has to be more than one: the computation takes smaller entries below the diagonal for zero.
const MOVE: f64 = 4.0;

/// Two eigenvalues belong together when their distance is no more than their errors times this.
///
/// When `m` equal eigenvalues share one eigenvector, rounding spreads them evenly over a circle. The distance of two
/// neighbors is then up to `m sin(π / m)` times as large as their errors, which is less than π.
const REACH: f64 = 4.0;

/// The eigenvalues of a matrix with their eigenvectors.
#[derive(Debug, Clone, PartialEq)]
pub struct Eigenvalues {
    /// The eigenvalues, each as often as its multiplicity says. The smallest real part comes first, and of two
    /// conjugates the one with the negative imaginary part.
    pub values: Vec<ComplexNumber>,

    /// How far each eigenvalue may be from the true one, or `None` when nobody can tell.
    pub value_errors: Vec<Option<f64>>,

    /// The positions of the eigenvalues which are too close to each other to tell them apart. They may be equal in fact.
    ///
    /// Only the space which the eigenvectors of such a group span together means something, not the single ones, and
    /// some of these eigenvectors may be nearly the same.
    pub groups: Vec<Vec<usize>>,

    /// The eigenvectors as the columns of a matrix, in the order of the eigenvalues. Each has the length 1, and its first
    /// entry which is not small is real and positive.
    pub vectors: Matrix,

    /// How far each eigenvector may be from the true one, as the length of the difference, or `None` when its
    /// eigenvalue belongs to a group.
    pub vector_errors: Vec<Option<f64>>,
}

/// Computes the eigenvalues and eigenvectors of a square matrix.
///
/// Every eigenvector passed a check: the matrix times the vector is the eigenvalue times the vector, up to the
/// rounding of the last digits.
///
/// `faer` always finds eigenvalues which belong to a matrix very close to the given one. For a real matrix which is not
/// symmetric, though, its eigenvectors may be wrong without any notice, e.g., when the entries differ by many orders of
/// magnitude. The computation with complex numbers finds them, but takes four times as long, so it only comes second.
///
/// When eigenvalues are equal, there may be fewer eigenvectors than eigenvalues, as for two integrators in a row. No
/// error bound says anything useful about such a matrix, because its eigenvectors are parallel. Changing the entries by
/// as much as rounding does anyway pulls these eigenvalues apart, by just as much as they are uncertain, so this is the
/// last way.
pub fn eigenvalues(matrix: &Matrix, input_error: InputError) -> Result<Eigenvalues, Failure> {
    if matrix.rows() != matrix.columns() {
        return Err(Failure::WrongShape);
    }

    let exponent = matrix.exponent();
    let input_error = input_error.scaled(exponent);
    let estimate = if matrix.is_hermitian() { hermitian(matrix, exponent, input_error) } else { None };
    let estimate = match estimate {
        Some(estimate) => estimate,
        None => general(matrix, exponent, input_error).ok_or(Failure::NotVerified)?,
    };

    estimate.into_result(exponent).ok_or(Failure::OutOfRange)
}

/// Eigenvalues with eigenvectors which passed their check.
struct Pairs {
    values: Vec<c64>,

    /// The eigenvectors as columns of length 1.
    vectors: Mat<c64>,

    /// The largest distance between `A v` and `λ v`.
    residual: f64,
}

impl Pairs {
    /// Checks eigenvectors, and brings them to the length 1. Returns `None` when one of them does not belong to its eigenvalue.
    fn check(matrix: &Mat<c64>, norm: f64, values: Vec<c64>, mut vectors: Mat<c64>) -> Option<Self> {
        if !(0..vectors.ncols()).all(|position| normalize(&mut vectors, position).is_normal()) {
            return None;
        }

        let products = matrix * &vectors;
        let mut residual = 0.0;
        for ((value, vector), product) in values.iter().zip(vectors.col_iter()).zip(products.col_iter()) {
            let distance = product.iter().zip(vector.iter()).map(|(left, right)| (left - value * right).norm_sqr()).sum::<f64>().sqrt();
            if distance.is_nan() || distance > MAX_RESIDUAL * norm {
                return None;
            }

            residual = distance.max(residual);
        }

        Some(Self { values, vectors, residual })
    }
}

/// Eigenvalues with everything which is known about their errors.
struct Estimate {
    values: Vec<c64>,
    vectors: Mat<c64>,

    /// Infinite when nobody can tell.
    value_errors: Vec<f64>,
    vector_errors: Vec<f64>,

    /// The smallest position of an eigenvalue of the same group, for each eigenvalue.
    groups: Vec<usize>,
}

impl Estimate {
    /// The largest error of an eigenvalue.
    fn worst(&self) -> f64 {
        self.value_errors.iter().copied().fold(0.0, f64::max)
    }

    /// Puts everything in order. Returns `None` when a number is too large for the original size of the matrix.
    fn into_result(self, exponent: i32) -> Option<Eigenvalues> {
        let size = self.values.len();
        let largest = self.values.iter().map(|value| value.norm()).fold(0.0, f64::max);
        let rank = |value: c64| if largest > 0.0 { (value.re / (largest * SAME_REAL_PART)).round() } else { 0.0 };
        let mut order: Vec<usize> = (0..size).collect();
        order.sort_by(|left, right| {
            let (left, right) = (self.values[*left], self.values[*right]);
            rank(left).partial_cmp(&rank(right)).unwrap_or(Ordering::Equal).then(left.im.total_cmp(&right.im)).then(left.re.total_cmp(&right.re))
        });

        let values: Vec<ComplexNumber> = order.iter().map(|position| self.values[*position]).map(|value| ComplexNumber { real: scale(value.re, exponent), imaginary: scale(value.im, exponent) }).collect();
        if !values.iter().all(|value| value.real.is_finite() && value.imaginary.is_finite()) {
            return None;
        }

        let ordered: Vec<usize> = order.iter().map(|position| self.groups[*position]).collect();
        let mut groups: Vec<Vec<usize>> = members_of(&ordered).into_values().filter(|members| members.len() > 1).collect();
        groups.sort();

        let (mut real, mut imaginary) = (vec![0.0; size * size], vec![0.0; size * size]);
        for (column, original) in order.iter().enumerate() {
            let vector: Vec<c64> = self.vectors.col(*original).iter().copied().collect();
            let phase = first_significant(&vector, |entry| entry.norm()).map_or(c64::ONE, |entry| entry.conj() / entry.norm());
            for (row, entry) in vector.iter().enumerate() {
                let entry = entry * phase;
                real[row * size + column] = entry.re;
                imaginary[row * size + column] = entry.im;
            }
        }

        let known = |error: f64| error.is_finite().then_some(error);
        Some(Eigenvalues {
            values,
            value_errors: order.iter().map(|position| known(scale(self.value_errors[*position], exponent))).collect(),
            groups,
            vectors: Matrix::new(size, size, real, Some(imaginary))?,
            vector_errors: order.iter().map(|position| known(self.vector_errors[*position])).collect(),
        })
    }
}

/// Brings a column to the length 1, and returns the length it had.
fn normalize(vectors: &mut Mat<c64>, position: usize) -> f64 {
    let length = vectors.col(position).norm_l2();
    vectors.col_mut(position).iter_mut().for_each(|entry| *entry /= length);
    length
}

/// The eigenvalues of a symmetric or Hermitian matrix. The entries of its eigenvectors form a unitary matrix, so no
/// eigenvalue moves by more than the entries do.
fn hermitian(matrix: &Matrix, exponent: i32, input_error: InputError) -> Option<Estimate> {
    let entries = matrix.scaled(exponent);
    let (values, vectors) = if matrix.imaginary().is_none() {
        let decomposition = matrix.scaled_real(exponent).self_adjoint_eigen(Side::Lower).ok()?;
        (decomposition.S().column_vector().iter().map(|value| c64::new(*value, 0.0)).collect(), complex(decomposition.U()))
    } else {
        let decomposition = entries.self_adjoint_eigen(Side::Lower).ok()?;
        (decomposition.S().column_vector().iter().map(|value| c64::new(value.re, 0.0)).collect(), decomposition.U().to_owned())
    };

    let size = entries.nrows();
    let norm = entries.norm_l2();
    let pairs = Pairs::check(&entries, norm, values, vectors)?;
    let off = (pairs.vectors.adjoint() * &pairs.vectors - Mat::<c64>::identity(size, size)).norm_max();
    if off.is_nan() || off > MAX_RESIDUAL {
        return None;
    }

    let error = pairs.residual + rounding_error(size, norm) + input_error.norm(norm, size as f64);
    let groups = group(&pairs.values, |_| error);
    let vector_errors = (0..size).map(|position| {
        let gap = distances(&pairs.values, position).fold(f64::INFINITY, f64::min);

        //
        // The theorem of Davis and Kahan bounds the sine of the angle to the true eigenvector. The gap to the true
        // eigenvalues may be smaller than the one to the computed ones:
        //
        if is_alone(&groups, position) { std::f64::consts::SQRT_2 * error / (gap - error) } else { f64::INFINITY }
    }).collect();

    Some(Estimate { value_errors: vec![error; size], vector_errors, groups, values: pairs.values, vectors: pairs.vectors })
}

/// The eigenvalues of any square matrix.
fn general(matrix: &Matrix, exponent: i32, input_error: InputError) -> Option<Estimate> {
    let balanced = BalancedMatrix::new(matrix.scaled(exponent));
    let is_real = matrix.imaginary().is_none();
    let first = find_pairs(&balanced.entries, &balanced.entries, is_real).map(|pairs| estimate(&balanced, pairs, input_error));

    //
    // Pulling two equal eigenvalues apart moves them by the square root of the rounding, and more of them by even more:
    //
    let best = f64::EPSILON.sqrt() * balanced.entries.norm_l2();
    if first.as_ref().is_some_and(|estimate| estimate.worst() <= best) {
        return first;
    }

    let moved = find_pairs(&balanced.entries, &moved_by_rounding(&balanced.entries, is_real), is_real).map(|pairs| estimate(&balanced, pairs, input_error));
    [first, moved].into_iter().flatten().min_by(|left, right| left.worst().total_cmp(&right.worst()))
}

/// Finds the eigenvalues and eigenvectors of `changed`, and checks whether they belong to `original` as well.
fn find_pairs(original: &Mat<c64>, changed: &Mat<c64>, is_real: bool) -> Option<Pairs> {
    let norm = original.norm_l2();
    let check = |decomposition: Eigen<f64>| Pairs::check(original, norm, decomposition.S().column_vector().iter().copied().collect(), decomposition.U().to_owned());
    let real = || Mat::from_fn(changed.nrows(), changed.ncols(), |row, column| changed[(row, column)].re).eigen().ok().and_then(check);
    is_real.then(real).flatten().or_else(|| Eigen::new(changed.as_ref()).ok().and_then(check))
}

/// Changes all entries of a matrix by about as much as rounding does, together about [`MOVE`] times the smallest step.
fn moved_by_rounding(entries: &Mat<c64>, is_real: bool) -> Mat<c64> {
    let step = MOVE * f64::EPSILON * entries.norm_l2() / (entries.nrows() as f64).sqrt();
    let mut state = 0u64;

    //
    // The changes look random but are the same on every run (SplitMix64):
    //
    let mut next = || {
        state = state.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mixed = (state ^ (state >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        let mixed = (mixed ^ (mixed >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        ((mixed ^ (mixed >> 31)) >> 11) as f64 / (1u64 << 52) as f64 - 1.0
    };

    Mat::from_fn(entries.nrows(), entries.ncols(), |row, column| entries[(row, column)] + c64::new(step * next(), if is_real { 0.0 } else { step * next() }))
}

/// Says how far eigenvalues and eigenvectors of a balanced matrix may be from the true ones, and brings the
/// eigenvectors back to the original matrix.
///
/// With the eigenvectors `V`, the matrix `V⁻¹ A V` has the computed eigenvalues on its diagonal, and the rows of
/// `V⁻¹` times the errors of `A` besides. By the theorem of Gershgorin, each eigenvalue therefore moves by no more
/// than the length of its row times the size of these errors, as long as the others are far enough away, see [`REACH`].
/// Eigenvalues which are not form a group, see [`error_of_group`].
fn estimate(balanced: &BalancedMatrix, pairs: Pairs, input_error: InputError) -> Estimate {
    let Pairs { values, mut vectors, residual } = pairs;
    let size = values.len();
    let inverse = vectors.partial_piv_lu().solve(Mat::<c64>::identity(size, size));
    let mut sensitivities = vec![0.0; size];
    for column in inverse.col_iter() {
        sensitivities.iter_mut().zip(column.iter()).for_each(|(sum, entry)| *sum += entry.norm_sqr());
    }

    let error = residual + rounding_error(size, balanced.entries.norm_l2()) + balanced.norm_of(input_error);
    let single: Vec<f64> = sensitivities.iter().map(|sum| if sum.is_finite() { sum.sqrt() * error } else { f64::INFINITY }).collect();
    let mut value_errors = single.clone();
    let mut groups: Vec<usize> = (0..size).collect();
    let mut known = HashMap::new();
    loop {
        let larger = group(&values, |position| REACH * value_errors[position]);
        if larger == groups {
            break;
        }

        groups = larger;
        for (first, members) in members_of(&groups).into_iter().filter(|(_, members)| members.len() > 1) {
            let of_group = *known.entry(members).or_insert_with_key(|members| error_of_group(balanced, &values, &vectors, &inverse, members, &single, error));
            groups.iter().zip(&mut value_errors).filter(|(group, _)| **group == first).for_each(|(_, error)| *error = of_group);
        }
    }

    drop(inverse);
    let lengths: Vec<f64> = (0..size).map(|position| {
        vectors.col_mut(position).iter_mut().zip(&balanced.factors).for_each(|(entry, factor)| *entry *= *factor);
        normalize(&mut vectors, position)
    }).collect();

    //
    // An eigenvector takes up a share of every other one, the larger the closer their eigenvalues are:
    //
    let vector_errors = (0..size).map(|position| {
        if !is_alone(&groups, position) {
            return f64::INFINITY;
        }

        let shares = (0..size).filter(|other| *other != position).map(|other| {
            let gap = (values[position] - values[other]).norm() - value_errors[position] - value_errors[other];
            single[other] * lengths[other] / gap
        });

        shares.sum::<f64>() / lengths[position]
    }).collect();

    Estimate { values, vectors, value_errors, vector_errors, groups }
}

/// How far the eigenvalues of a group may be from the true ones.
///
/// There are two bounds, and the smaller one counts:
///
/// - The theorem of Gershgorin adds up the errors of all members. When there are fewer eigenvectors than eigenvalues,
///   this is about right.
/// - When there are as many, they still point in arbitrary directions of the space they span, which makes the errors of
///   the single ones look large. The matrix does the same to every direction of that space, though: it multiplies it by
///   the center of the group. How much it deviates from that, together with the errors of the matrix, bounds the
///   distance to the center.
fn error_of_group(balanced: &BalancedMatrix, values: &[c64], vectors: &Mat<c64>, inverse: &Mat<c64>, members: &[usize], single: &[f64], error: f64) -> f64 {
    let (size, count) = (values.len(), members.len());
    let sum = count as f64 * members.iter().map(|position| single[*position]).fold(0.0, f64::max);

    let decomposition = Mat::from_fn(size, count, |row, column| vectors[(row, members[column])]).qr();
    let basis = decomposition.compute_thin_Q();
    let center = members.iter().map(|position| values[*position]).sum::<c64>() / count as f64;
    let deviation = basis.adjoint() * (&balanced.entries * &basis) - Mat::from_fn(count, count, |row, column| if row == column { center } else { c64::ZERO });
    let sensitivity = decomposition.thin_R() * Mat::from_fn(count, size, |row, column| inverse[(members[row], column)]);
    let radius = members.iter().map(|position| (values[*position] - center).norm()).fold(0.0, f64::max);
    let around_center = radius + deviation.norm_l2() + sensitivity.norm_l2() * error;

    //
    // The smaller one of the two, or the other one when one is not a number:
    //
    sum.min(around_center)
}

/// The members of each group by its smallest position.
fn members_of(groups: &[usize]) -> BTreeMap<usize, Vec<usize>> {
    let mut members = BTreeMap::<usize, Vec<usize>>::new();
    for (position, group) in groups.iter().enumerate() {
        members.entry(*group).or_default().push(position);
    }

    members
}

/// The distances from one eigenvalue to all others.
fn distances(values: &[c64], position: usize) -> impl Iterator<Item = f64> {
    values.iter().enumerate().filter(move |(other, _)| *other != position).map(move |(_, value)| (value - values[position]).norm())
}

/// Finds the eigenvalues which are too close to each other to tell them apart. Returns the smallest position in the group of each.
fn group(values: &[c64], error_of: impl Fn(usize) -> f64) -> Vec<usize> {
    let mut groups: Vec<usize> = (0..values.len()).collect();
    for (position, value) in values.iter().enumerate() {
        for other in 0..position {
            let (first, second) = (groups[other], groups[position]);
            if first != second && (value - values[other]).norm() <= error_of(position) + error_of(other) {
                let (kept, replaced) = (first.min(second), first.max(second));
                groups[..=position].iter_mut().filter(|group| **group == replaced).for_each(|group| *group = kept);
            }
        }
    }

    groups
}

/// Whether an eigenvalue is the only one in its group.
fn is_alone(groups: &[usize], position: usize) -> bool {
    groups.iter().filter(|group| **group == groups[position]).count() == 1
}

fn complex(matrix: MatRef<'_, f64>) -> Mat<c64> {
    Mat::from_fn(matrix.nrows(), matrix.ncols(), |row, column| c64::new(matrix[(row, column)], 0.0))
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::test_matrices::{Numbers, complex, real, with_eigenvalues};

    fn solve(matrix: &Matrix) -> Eigenvalues {
        solve_with(matrix, InputError::default())
    }

    fn solve_with(matrix: &Matrix, input_error: InputError) -> Eigenvalues {
        let found = eigenvalues(matrix, input_error).expect("The matrix has eigenvalues.");
        assert!(residual(matrix, &found) < 1e-12, "{}", residual(matrix, &found));
        found
    }

    /// The largest distance between `A v` and `λ v`, as a share of the size of the original matrix.
    fn residual(matrix: &Matrix, found: &Eigenvalues) -> f64 {
        let (entries, vectors) = (matrix.scaled(matrix.exponent()), found.vectors.scaled(0));
        let products = &entries * &vectors;
        let distance = |column: usize| {
            let value = c64::new(scale(found.values[column].real, -matrix.exponent()), scale(found.values[column].imaginary, -matrix.exponent()));
            (0..vectors.nrows()).map(|row| (products[(row, column)] - value * vectors[(row, column)]).norm_sqr()).sum::<f64>().sqrt()
        };

        (0..vectors.ncols()).map(distance).fold(0.0, f64::max) / entries.norm_l2().max(f64::MIN_POSITIVE)
    }

    /// Checks that no eigenvalue is farther from a true one than its error says.
    fn assert_errors_cover(found: &Eigenvalues, truth: &[(f64, f64)], what: &str) {
        for (value, error) in found.values.iter().zip(&found.value_errors) {
            let distance = truth.iter().map(|(real, imaginary)| (value.real - real).hypot(value.imaginary - imaginary)).fold(f64::INFINITY, f64::min);
            assert!(error.is_none_or(|error| distance <= error), "{what}: {value:?} is off by {distance:e}, not by {error:?} at most.");
        }
    }

    /// The largest error of all eigenvalues.
    fn worst(found: &Eigenvalues) -> f64 {
        found.value_errors.iter().map(|error| error.unwrap_or(f64::INFINITY)).fold(0.0, f64::max)
    }

    fn real_values(found: &Eigenvalues) -> Vec<f64> {
        found.values.iter().map(|value| {
            assert_eq!(value.imaginary, 0.0);
            value.real
        }).collect()
    }

    #[test]
    fn finds_the_eigenvalues_of_a_symmetric_matrix() {
        let found = solve(&real(2, 2, |row, column| if row == column { 2.0 } else { 1.0 }));
        let half = 0.5f64.sqrt();
        for (value, expected) in real_values(&found).into_iter().zip([1.0, 3.0]) {
            assert!((value - expected).abs() < 1e-15);
        }

        for (entry, expected) in found.vectors.real().iter().zip([half, half, -half, half]) {
            assert!((entry - expected).abs() < 1e-15, "{:?}", found.vectors);
        }

        assert_eq!(found.vectors.imaginary(), None);
        assert_eq!(found.groups, Vec::<Vec<usize>>::new());
        assert!(worst(&found) < 1e-14);
    }

    #[test]
    fn finds_complex_eigenvalues_of_a_real_matrix() {
        let found = solve(&real(2, 2, |row, column| [[0.0, -1.0], [1.0, 0.0]][row][column]));
        assert_errors_cover(&found, &[(0.0, 1.0), (0.0, -1.0)], "rotation");
        assert!(found.values[0].imaginary < 0.0 && found.values[1].imaginary > 0.0, "The negative imaginary part comes first.");
        assert!(worst(&found) < 1e-14);
    }

    #[test]
    fn finds_the_eigenvalues_of_complex_matrices() {
        let hermitian = solve(&complex(2, 2, |row, column| [[(2.0, 0.0), (0.0, 1.0)], [(0.0, -1.0), (2.0, 0.0)]][row][column]));
        assert_errors_cover(&hermitian, &[(1.0, 0.0), (3.0, 0.0)], "Hermitian");
        real_values(&hermitian);

        let triangular = solve(&complex(3, 3, |row, column| if row > column { (0.0, 0.0) } else { (row as f64 + 1.0, column as f64) }));
        assert_errors_cover(&triangular, &[(1.0, 0.0), (2.0, 1.0), (3.0, 2.0)], "triangular");
        assert!(worst(&hermitian).max(worst(&triangular)) < 1e-13);
    }

    #[test]
    fn never_says_that_a_wrong_digit_is_right() {
        let mut numbers = Numbers(1);
        for round in 0..600 {
            let mut spec = Vec::new();
            let size = numbers.whole(2, 14) as usize;
            while spec.len() < size {
                let value = numbers.whole(-9, 9);
                let length = if round % 3 == 0 { 1 } else { numbers.whole(1, 4) as usize };
                let is_chain = round % 3 == 2;
                spec.extend((1..=length).map(|position| (value, is_chain && position < length)));
            }

            let truth: Vec<_> = spec.iter().map(|(value, _)| (*value, 0.0)).collect();
            let found = solve(&with_eigenvalues(&mut numbers, &spec));
            assert_errors_cover(&found, &truth, &format!("{spec:?}"));

            //
            // Without chains, equal eigenvalues cost no digits:
            //
            if round % 3 < 2 {
                assert!(worst(&found) < 1e-7, "{spec:?}: {:e}", worst(&found));
            }
        }
    }

    #[test]
    fn says_how_far_eigenvectors_are_off() {
        //
        // The eigenvectors of `L D L⁻¹` are the columns of `L`. The entries above the diagonal of `L` are zero, and the
        // one on it is one, so the phase is right already:
        //
        let mut numbers = Numbers(2);
        for size in 2..16 {
            let mut same = Numbers(numbers.0);
            let spec: Vec<_> = (0..size).map(|position| (position as f64 * 2.0 - 7.0, false)).collect();
            let found = solve(&with_eigenvalues(&mut numbers, &spec));
            for column in 0..size {
                let mut truth = vec![0.0; size];
                truth[column] = 1.0;
                truth[column + 1..].iter_mut().for_each(|entry| *entry = same.whole(-1, 1));
                let length = truth.iter().map(|entry| entry * entry).sum::<f64>().sqrt();
                let distance = (0..size).map(|row| (found.vectors.real()[row * size + column] - truth[row] / length).powi(2)).sum::<f64>().sqrt();
                let error = found.vector_errors[column].expect("All eigenvalues differ.");
                assert!(distance <= error && error < 1e-8, "{size}, {column}: {distance:e}, {error:e}");
            }
        }
    }

    #[test]
    fn knows_a_large_symmetric_matrix() {
        //
        // The eigenvalues of the second difference are known in closed form:
        //
        let size = 300;
        let found = solve(&real(size, size, |row, column| match row.abs_diff(column) {
            0 => 2.0,
            1 => -1.0,
            _ => 0.0,
        }));

        for (position, (value, error)) in real_values(&found).into_iter().zip(&found.value_errors).enumerate() {
            let expected = 2.0 - 2.0 * ((position + 1) as f64 * std::f64::consts::PI / (size + 1) as f64).cos();
            assert!((value - expected).abs() <= error.unwrap(), "{position}: {value}");
        }

        assert!(found.vector_errors.iter().all(Option::is_some));
        assert!(worst(&found) < 1e-12);
    }

    #[test]
    fn different_units_cost_no_digits() {
        let mut numbers = Numbers(3);
        let spec: Vec<_> = (0..8).map(|position| (position as f64 - 3.5, false)).collect();
        let matrix = with_eigenvalues(&mut numbers, &spec);
        let units = [1.0, 1e9, 1e-6, 1e3, 1e-9, 1e6, 1.0, 1e-3];
        let mixed = real(8, 8, |row, column| matrix.real()[row * 8 + column] * units[row] / units[column]);
        let found = eigenvalues(&mixed, InputError::default()).unwrap();
        assert_errors_cover(&found, &spec.iter().map(|(value, _)| (*value, 0.0)).collect::<Vec<_>>(), "units");
        assert!(worst(&found) < 1e-10, "{:e}", worst(&found));
    }

    #[test]
    fn finds_what_the_library_gets_wrong() {
        let mut numbers = Numbers(4);
        for round in 0..150 {
            let size = numbers.whole(2, 40) as usize;
            let units: Vec<f64> = (0..size).map(|position| 10f64.powf(-14.0 * position as f64 / size as f64)).collect();
            let shift = numbers.whole(1, size as i64) as usize;
            let matrix = match round % 6 {
                0 => real(size, size, |row, column| if row == column { numbers.whole(1, 2) } else { 1e-20 * numbers.whole(-3, 3) }),
                1 => real(size, size, |row, column| numbers.fraction() * units[row] * units[column]),
                2 => real(size, size, |row, column| ((column + shift) % size == row) as u8 as f64),
                3 => real(size, size, |row, column| if column == 0 { numbers.whole(-9, 9) } else { (column == row + 1) as u8 as f64 }),
                4 => real(size, size, |row, column| if row / 4 == column / 4 { numbers.whole(-5, 5) } else { 0.0 }),
                _ => complex(size, size, |row, column| if row == column { (numbers.whole(1, 3), numbers.whole(-1, 1)) } else { (1e-18 * numbers.fraction(), 0.0) }),
            };

            let found = solve(&matrix);
            let trace = |part: &[f64]| part.iter().step_by(size + 1).sum::<f64>();
            let expected = (trace(matrix.real()), matrix.imaginary().map_or(0.0, trace));
            let sum = found.values.iter().fold((0.0, 0.0), |sum, value| (sum.0 + value.real, sum.1 + value.imaginary));
            assert!((sum.0 - expected.0).hypot(sum.1 - expected.1) < 1e-12 * size as f64 * matrix.real().iter().fold(1.0, |most: f64, entry| most.max(entry.abs())), "{round}: {sum:?} instead of {expected:?}");
        }
    }

    #[test]
    fn groups_equal_eigenvalues() {
        let identity = solve(&real(5, 5, |row, column| (row == column) as u8 as f64));
        assert_eq!(real_values(&identity), [1.0; 5]);
        assert_eq!(identity.groups, [[0, 1, 2, 3, 4]]);
        assert_eq!(identity.vector_errors, [None; 5]);
        assert!(worst(&identity) < 1e-14, "Equal eigenvalues of a symmetric matrix cost no digits.");

        let two_pairs = solve(&with_eigenvalues(&mut Numbers(5), &[(4.0, false), (-1.0, false), (4.0, false), (2.0, false), (-1.0, false)]));
        assert_eq!(two_pairs.groups, [[0, 1], [3, 4]]);
        assert_eq!(two_pairs.vector_errors.iter().map(Option::is_some).collect::<Vec<_>>(), [false, false, true, false, false]);
    }

    #[test]
    fn stays_useful_when_eigenvectors_are_missing() {
        //
        // Two integrators in a row, as in the model of a satellite, have one eigenvector for two eigenvalues:
        //
        let integrators = solve(&real(4, 4, |row, column| [[0.0, 1.0, 0.0, 0.0], [0.0, 0.0, 0.0, 0.0], [0.0, 0.0, -2.0, 1.0], [0.0, 0.0, 0.0, -3.0]][row][column]));
        assert_errors_cover(&integrators, &[(0.0, 0.0), (-2.0, 0.0), (-3.0, 0.0)], "integrators");
        assert_eq!(integrators.groups, [[2, 3]]);
        assert!(worst(&integrators) < 1e-6);
        assert!(integrators.value_errors[0].unwrap() < 1e-13, "The other eigenvalues keep their digits.");

        for size in [16, 20, 40, 100] {
            let chain = solve(&real(size, size, |row, column| (column == row + 1) as u8 as f64));
            assert_errors_cover(&chain, &[(0.0, 0.0)], "chain");
        }
    }

    #[test]
    fn counts_what_is_uncertain_about_the_entries() {
        let mut numbers = Numbers(6);
        for round in 0..100 {
            let spec: Vec<_> = (0..6).map(|position| (position as f64 * 3.0 - 7.0, false)).collect();
            let matrix = with_eigenvalues(&mut numbers, &spec);
            let input_error = if round % 2 == 0 { InputError { relative: 1e-6, absolute: 0.0 } } else { InputError { relative: 0.0, absolute: 1e-6 } };
            let given = real(6, 6, |row, column| {
                let entry = matrix.real()[row * 6 + column];
                entry + numbers.fraction() * (input_error.relative * entry.abs() + input_error.absolute)
            });

            let found = solve_with(&given, input_error);
            assert_errors_cover(&found, &spec.iter().map(|(value, _)| (*value, 0.0)).collect::<Vec<_>>(), "input error");
            assert!((1e-7..1e-1).contains(&worst(&found)), "{:e}", worst(&found));
        }

        let symmetric = eigenvalues(&real(3, 3, |row, column| (row + column) as f64), InputError { relative: 0.0, absolute: 0.01 }).unwrap();
        assert!((worst(&symmetric) - 0.03).abs() < 1e-9, "Three rows with three errors of 0.01 each");
    }

    #[test]
    fn takes_the_smallest_and_the_largest_numbers() {
        for exponent in [-1000, -500, 500, 1000] {
            let entry = |row: usize, column: usize| [[2.0, 1.0], [3.0, 5.0]][row][column];
            let expected = solve(&real(2, 2, entry));
            let found = solve(&real(2, 2, |row, column| scale(entry(row, column), exponent)));
            for (value, expected) in found.values.iter().zip(&expected.values) {
                assert_eq!(value.real, scale(expected.real, exponent));
            }

            assert_eq!(found.vectors, expected.vectors);
        }

        assert_eq!(eigenvalues(&real(4, 4, |_, _| f64::MAX), InputError::default()), Err(Failure::OutOfRange));
    }

    #[test]
    fn takes_the_smallest_matrices() {
        let single = solve(&real(1, 1, |_, _| -7.5));
        assert_eq!((real_values(&single), single.vectors.real()), (vec![-7.5], &[1.0][..]));
        assert_eq!(single.vector_errors, [Some(0.0)], "There is no other eigenvector it could contain.");

        let zero = solve(&real(3, 3, |_, _| 0.0));
        assert_eq!((real_values(&zero), worst(&zero)), (vec![0.0; 3], 0.0));
        assert_eq!(eigenvalues(&real(2, 3, |_, _| 1.0), InputError::default()), Err(Failure::WrongShape));
    }

    #[test]
    fn takes_a_thousand_rows() {
        let mut numbers = Numbers(7);
        let size = 1_000;
        let found = solve(&real(size, size, |_, _| numbers.fraction()));
        assert_eq!(found.values.len(), size);
        assert!(worst(&found) < 1e-9, "{:e}", worst(&found));
    }
}