//! Matrices for the tests of this package.

use crate::Matrix;

/// Numbers which look random but are the same on every run (SplitMix64).
pub(crate) struct Numbers(pub(crate) u64);

impl Numbers {
    fn next(&mut self) -> u64 {
        self.0 = self.0.wrapping_add(0x9E37_79B9_7F4A_7C15);
        let mixed = (self.0 ^ (self.0 >> 30)).wrapping_mul(0xBF58_476D_1CE4_E5B9);
        let mixed = (mixed ^ (mixed >> 27)).wrapping_mul(0x94D0_49BB_1331_11EB);
        mixed ^ (mixed >> 31)
    }

    /// The next whole number from the first up to and including the last one.
    pub(crate) fn whole(&mut self, first: i64, last: i64) -> f64 {
        (first + (self.next() % (last - first + 1) as u64) as i64) as f64
    }

    /// The next number between -1 and 1.
    pub(crate) fn fraction(&mut self) -> f64 {
        (self.next() >> 11) as f64 / (1u64 << 52) as f64 - 1.0
    }
}

/// A real matrix whose entries follow from their row and column.
pub(crate) fn real(rows: usize, columns: usize, mut entry: impl FnMut(usize, usize) -> f64) -> Matrix {
    let entries = (0..rows * columns).map(|position| entry(position / columns, position % columns)).collect();
    Matrix::new(rows, columns, entries, None).expect("The entries of a test matrix are finite.")
}

/// A complex matrix whose entries follow from their row and column.
pub(crate) fn complex(rows: usize, columns: usize, mut entry: impl FnMut(usize, usize) -> (f64, f64)) -> Matrix {
    let (real, imaginary) = (0..rows * columns).map(|position| entry(position / columns, position % columns)).unzip();
    Matrix::new(rows, columns, real, Some(imaginary)).expect("The entries of a test matrix are finite.")
}

/// The matrix `L J L⁻¹` with whole numbers, whose eigenvalues are exactly those of `J`.
///
/// `J` has the given eigenvalues on its diagonal, and a one next to each eigenvalue which equals the following one and
/// is marked as chained to it. `L` is a lower triangular matrix with ones on its diagonal.
pub(crate) fn with_eigenvalues(numbers: &mut Numbers, eigenvalues: &[(f64, bool)]) -> Matrix {
    let size = eigenvalues.len();
    let at = |row: usize, column: usize| row * size + column;
    let (mut left, mut inverse) = (vec![0.0; size * size], vec![0.0; size * size]);
    for column in 0..size {
        left[at(column, column)] = 1.0;
        inverse[at(column, column)] = 1.0;
        for row in column + 1..size {
            left[at(row, column)] = numbers.whole(-1, 1);
        }
    }

    for column in 0..size {
        for row in column + 1..size {
            inverse[at(row, column)] = -(column..row).map(|other| left[at(row, other)] * inverse[at(other, column)]).sum::<f64>();
        }
    }

    //
    // Every entry of the result is a sum of small whole numbers, so nothing is rounded:
    //
    let entry = |row: usize, column: usize| {
        (0..size).map(|middle| {
            let chained = if middle > 0 && eigenvalues[middle - 1].1 { left[at(row, middle - 1)] } else { 0.0 };
            (left[at(row, middle)] * eigenvalues[middle].0 + chained) * inverse[at(middle, column)]
        }).sum()
    };

    real(size, size, entry)
}