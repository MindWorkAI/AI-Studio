//! The matrices this package takes and returns.

use faer::{Mat, MatRef, c64};

/// A complex number.
#[derive(Debug, Clone, Copy, PartialEq)]
pub struct ComplexNumber {
    pub real: f64,
    pub imaginary: f64,
}

/// A matrix with at least one entry, all of which are finite.
#[derive(Debug, Clone, PartialEq)]
pub struct Matrix {
    rows: usize,
    columns: usize,
    real: Vec<f64>,
    imaginary: Option<Vec<f64>>,
}

impl Matrix {
    /// Creates a matrix from its entries, row by row. `imaginary` is `None` when all entries are real.
    ///
    /// Returns `None` when there is no entry, when the number of entries does not fit the size, or when an entry is
    /// not finite.
    pub fn new(rows: usize, columns: usize, real: Vec<f64>, imaginary: Option<Vec<f64>>) -> Option<Self> {
        let count = rows.checked_mul(columns).filter(|count| *count > 0)?;
        let parts = || std::iter::once(&real).chain(&imaginary);
        let fits = parts().all(|part| part.len() == count && part.iter().all(|entry| entry.is_finite()));

        //
        // Many a matrix with imaginary parts has none in fact, and real entries are faster to compute with:
        //
        fits.then(|| Self { rows, columns, real, imaginary: imaginary.filter(|part| part.iter().any(|entry| *entry != 0.0)) })
    }

    pub fn rows(&self) -> usize {
        self.rows
    }

    pub fn columns(&self) -> usize {
        self.columns
    }

    /// The real parts of all entries, row by row.
    pub fn real(&self) -> &[f64] {
        &self.real
    }

    /// The imaginary parts of all entries, row by row, or `None` when all of them are zero.
    pub fn imaginary(&self) -> Option<&[f64]> {
        self.imaginary.as_deref()
    }

    /// The real and the imaginary parts of all entries, without copying them.
    pub fn into_parts(self) -> (Vec<f64>, Option<Vec<f64>>) {
        (self.real, self.imaginary)
    }

    /// Whether the matrix equals its conjugate transpose, i.e., whether it is symmetric when its entries are real.
    pub(crate) fn is_hermitian(&self) -> bool {
        let size = self.rows;
        size == self.columns
            && (0..size).all(|row| {
                (0..=row).all(|column| {
                    let (entry, mirrored) = (row * size + column, column * size + row);
                    self.real[entry] == self.real[mirrored] && self.imaginary.as_ref().is_none_or(|part| part[entry] == -part[mirrored])
                })
            })
    }

    /// The exponent of the power of two by which the entries have to be divided so that the largest one lies between
    /// one and two. Dividing by it changes no digit, and keeps the squares of the entries away from the ends of the
    /// floating-point numbers.
    pub(crate) fn exponent(&self) -> i32 {
        let largest = self.real.iter().chain(self.imaginary.iter().flatten()).fold(0.0, |largest: f64, entry| largest.max(entry.abs()));
        if largest == 0.0 {
            return 0;
        }

        //
        // The smallest numbers have no exponent of their own:
        //
        let (largest, shift) = if largest.is_normal() { (largest, 0) } else { (scale(largest, 64), 64) };
        (largest.to_bits() >> (f64::MANTISSA_DIGITS - 1)) as i32 - f64::MAX_EXP + 1 - shift
    }

    /// The real parts of the entries, divided by a power of two.
    pub(crate) fn scaled_real(&self, exponent: i32) -> Mat<f64> {
        let entries = MatRef::from_row_major_slice(&self.real, self.rows, self.columns);
        Mat::from_fn(self.rows, self.columns, |row, column| scale(entries[(row, column)], -exponent))
    }

    /// The entries, divided by a power of two.
    pub(crate) fn scaled(&self, exponent: i32) -> Mat<c64> {
        Mat::from_fn(self.rows, self.columns, |row, column| {
            let entry = row * self.columns + column;
            c64::new(scale(self.real[entry], -exponent), self.imaginary.as_ref().map_or(0.0, |part| scale(part[entry], -exponent)))
        })
    }
}

/// How far the entries of a matrix may be from the numbers they stand for, apart from their rounding to
/// floating-point numbers, which always counts.
///
/// Each entry `a` is off by no more than `relative * |a| + absolute`.
#[derive(Debug, Clone, Copy, Default, PartialEq)]
pub struct InputError {
    pub relative: f64,
    pub absolute: f64,
}

impl InputError {
    /// The error of a matrix whose entries were divided by a power of two.
    pub(crate) fn scaled(self, exponent: i32) -> Self {
        Self { relative: self.relative, absolute: scale(self.absolute, -exponent) }
    }

    /// The norm of what may be wrong about a matrix, given the norm of the matrix and the norm of the units its entries have.
    pub(crate) fn norm(self, of_matrix: f64, of_units: f64) -> f64 {
        self.relative * of_matrix + self.absolute * of_units
    }
}

/// The norm of the rounding errors of the entries of a matrix, and of the check of its results.
pub(crate) fn rounding_error(size: usize, norm: f64) -> f64 {
    f64::EPSILON * (size as f64).sqrt() * norm
}

/// The first entry of a vector which is at least half as large as its largest one.
///
/// It decides about the sign of the vector. The largest entry would let the rounding decide when two have the same size.
pub(crate) fn first_significant<T: Copy>(vector: &[T], size_of: impl Fn(T) -> f64) -> Option<T> {
    let largest = vector.iter().map(|entry| size_of(*entry)).fold(0.0, f64::max);
    vector.iter().copied().find(|entry| largest > 0.0 && size_of(*entry) >= largest / 2.0)
}

/// Multiplies a number by a power of two. The power itself may lie beyond the floating-point numbers.
pub(crate) fn scale(value: f64, exponent: i32) -> f64 {
    let half = exponent / 2;
    value * 2f64.powi(half) * 2f64.powi(exponent - half)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn takes_only_entries_which_fit_the_size_and_are_finite() {
        assert!(Matrix::new(2, 2, vec![1.0; 4], None).is_some());
        assert!(Matrix::new(2, 2, vec![1.0; 4], Some(vec![1.0; 4])).is_some());
        assert!(Matrix::new(2, 2, vec![1.0; 3], None).is_none());
        assert!(Matrix::new(2, 2, vec![1.0; 4], Some(vec![1.0; 3])).is_none());
        assert!(Matrix::new(0, 2, Vec::new(), None).is_none());
        assert!(Matrix::new(usize::MAX, 2, vec![1.0; 4], None).is_none());
        assert!(Matrix::new(1, 2, vec![1.0, f64::NAN], None).is_none());
        assert!(Matrix::new(1, 2, vec![1.0; 2], Some(vec![0.0, f64::INFINITY])).is_none());
    }

    #[test]
    fn forgets_imaginary_parts_which_are_all_zero() {
        assert_eq!(Matrix::new(1, 2, vec![1.0, 2.0], Some(vec![0.0, -0.0])).unwrap().imaginary(), None);
    }

    #[test]
    fn knows_hermitian_matrices() {
        let matrix = |real: [f64; 4], imaginary: Option<[f64; 4]>| Matrix::new(2, 2, real.to_vec(), imaginary.map(|part| part.to_vec())).unwrap();
        assert!(matrix([1.0, 2.0, 2.0, 3.0], None).is_hermitian());
        assert!(matrix([1.0, 2.0, 2.0, 3.0], Some([0.0, 4.0, -4.0, 0.0])).is_hermitian());
        assert!(!matrix([1.0, 2.0, 2.5, 3.0], None).is_hermitian());
        assert!(!matrix([1.0, 2.0, 2.0, 3.0], Some([0.0, 4.0, 4.0, 0.0])).is_hermitian());
        assert!(!matrix([1.0, 2.0, 2.0, 3.0], Some([1.0, 0.0, 0.0, 0.0])).is_hermitian());
        assert!(!Matrix::new(1, 2, vec![1.0, 1.0], None).unwrap().is_hermitian());
    }

    #[test]
    fn scaling_changes_no_digit() {
        for largest in [3.7e-310, 1.1e-200, 0.3, 1.0, 9.9e307, f64::MAX] {
            let matrix = Matrix::new(1, 2, vec![largest, -largest / 4.0], None).unwrap();
            let exponent = matrix.exponent();
            let scaled = matrix.scaled_real(exponent);
            assert!((1.0..2.0).contains(&scaled[(0, 0)]), "{largest}: {}", scaled[(0, 0)]);
            assert_eq!(scale(scaled[(0, 0)], exponent), largest);
        }
    }
}