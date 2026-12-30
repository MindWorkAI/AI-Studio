//! Brings the rows and columns of a matrix to about the same size before its eigenvalues are computed.

use faer::{Mat, c64};

use crate::InputError;

/// No row grows or shrinks by more than two to the power of this, so that the squares of its entries stay finite.
const MAX_EXPONENT: i32 = 250;

/// By how much rows and columns have to shrink together so that one more step is worth it.
const WORTHWHILE: f64 = 0.95;

/// A matrix with the same eigenvalues whose rows and columns have about the same size.
///
/// When the rows of a matrix belong to quantities with different units, its entries may differ by many orders of
/// magnitude, and the rounding of the largest ones hides the small eigenvalues. `faer` leaves this to its caller.
/// Dividing a row by a number and multiplying the column of the same position by it changes no eigenvalue. The
/// numbers are powers of two, so no digit changes either.
///
/// This is the algorithm of Parlett and Reinsch, with the Euclidean norm as James, Langou, and Lowery proposed.
pub(crate) struct BalancedMatrix {
    pub(crate) entries: Mat<c64>,

    /// The number each row was divided by. An eigenvector of the original matrix is the one of the balanced matrix
    /// with each entry multiplied by it.
    pub(crate) factors: Vec<f64>,
}

impl BalancedMatrix {
    pub(crate) fn new(mut entries: Mat<c64>) -> Self {
        let mut exponents = vec![0i32; entries.nrows()];
        loop {
            let mut is_balanced = true;
            for (position, exponent) in exponents.iter_mut().enumerate() {
                let column = entries.col(position).norm_l2();
                let row = entries.row(position).norm_l2();
                if column == 0.0 || row == 0.0 {
                    continue;
                }

                let wanted = ((row / column).log2() / 2.0).round() as i32;
                let step = (*exponent + wanted).clamp(-MAX_EXPONENT, MAX_EXPONENT) - *exponent;
                let factor = 2f64.powi(step);
                if column * factor + row / factor >= WORTHWHILE * (column + row) {
                    continue;
                }

                is_balanced = false;
                *exponent += step;
                entries.col_mut(position).iter_mut().for_each(|entry| *entry *= factor);
                entries.row_mut(position).iter_mut().for_each(|entry| *entry /= factor);
            }

            if is_balanced {
                break;
            }
        }

        Self { entries, factors: exponents.into_iter().map(|exponent| 2f64.powi(exponent)).collect() }
    }

    /// The norm of what may be wrong about the entries, given the error of the original entries.
    pub(crate) fn norm_of(&self, error: InputError) -> f64 {
        let columns = self.factors.iter().map(|factor| factor.powi(2)).sum::<f64>().sqrt();
        let rows = self.factors.iter().map(|factor| factor.powi(-2)).sum::<f64>().sqrt();
        error.norm(self.entries.norm_l2(), columns * rows)
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn undoes_different_units() {
        let original = Mat::from_fn(4, 4, |row, column| c64::new((1 + row + 2 * column) as f64, column as f64));
        let units = [1.0, 2f64.powi(40), 2f64.powi(-30), 2f64.powi(7)];
        let balanced = BalancedMatrix::new(Mat::from_fn(4, 4, |row, column| original[(row, column)] * units[row] / units[column]));

        assert!(balanced.entries.norm_l2() < 1.5 * original.norm_l2(), "{}", balanced.entries.norm_l2());
        for row in 0..4 {
            for column in 0..4 {
                let restored = balanced.entries[(row, column)] * balanced.factors[row] / balanced.factors[column];
                assert_eq!(restored, original[(row, column)] * units[row] / units[column], "Balancing must not change a digit.");
            }
        }
    }

    #[test]
    fn leaves_a_balanced_matrix_and_empty_rows_alone() {
        for entries in [Mat::from_fn(5, 5, |row, column| c64::new((row * column) as f64, 0.0)), Mat::from_fn(5, 5, |row, column| c64::new((row < column) as u8 as f64, 0.0)), Mat::zeros(3, 3)] {
            let balanced = BalancedMatrix::new(entries.clone());
            assert!(balanced.entries.norm_l2() <= entries.norm_l2());
        }

        assert_eq!(BalancedMatrix::new(Mat::zeros(3, 3)).factors, [1.0; 3]);
    }

    #[test]
    fn stops_for_the_most_extreme_entries() {
        let mut entries = Mat::<c64>::zeros(3, 3);
        for (row, column, value) in [(0, 1, 1.0), (1, 2, 1e-300), (2, 0, 1e-300), (1, 0, 1e-308)] {
            entries[(row, column)] = c64::new(value, 0.0);
        }

        let balanced = BalancedMatrix::new(entries);
        assert!(balanced.factors.iter().all(|factor| factor.is_finite() && *factor > 0.0));
        assert!(balanced.entries.norm_l2().is_finite());
    }
}