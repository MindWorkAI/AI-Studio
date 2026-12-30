//! Computes eigenvalues, singular values, and least squares with decimals, and says how many of their digits are right.
//!
//! AI Studio shows the results to users who rely on them, but no algorithm for decimals is right for every matrix: a
//! library may fail without saying so, and the numbers of some matrices are uncertain no matter how one computes them.
//! Therefore, nothing leaves this package unchecked:
//!
//! - Every result is put back into the matrix it belongs to. What does not fit takes another way, see
//!   [`eigenvalues`], and when no way leads to a result which fits, there is a [`Failure`] and no result.
//! - Every number comes with the most it may differ from the true one. This covers the rounding of the computation
//!   and what is uncertain about the entries already, see [`InputError`].
//!
//! This is a package of its own for one reason: a development build optimizes packages the runtime depends on, when
//! `Cargo.toml` says so, but never the code of the runtime itself. The decompositions of `faer` are generic, so the
//! compiler builds them together with the code which calls them. Without that, they would take a hundred times as long.

mod balancing;
mod eigenvalues;
mod least_squares;
mod matrix;
mod singular_values;

#[cfg(test)]
mod test_matrices;

pub use eigenvalues::{Eigenvalues, eigenvalues};
pub use least_squares::{LeastSquares, LeastSquaresSolution, least_squares};
pub use matrix::{ComplexNumber, InputError, Matrix};
pub use singular_values::{Condition, SingularValues, singular_values};

/// Why there is no result.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Failure {
    /// The matrix has another shape than the computation needs.
    WrongShape,

    /// The matrix has complex entries, but the computation takes real ones only.
    ComplexEntries,

    /// No way led to a result which passed its check.
    NotVerified,

    /// The result has numbers which are too large for a floating-point number.
    OutOfRange,
}