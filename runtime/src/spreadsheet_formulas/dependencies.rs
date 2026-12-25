//! Which formula needs the result of which other one.

use super::formula::CheckedFormula;
use super::issue::{Finding, FormulaIssue, FormulaIssueCode};
use super::sheet::{Area, Position};

/// The most cells of a circle which an issue names. A circle can go through a whole column.
const MAX_NAMED_CELLS: usize = 10;

/// A formula and the cell it stands in.
pub(super) struct FormulaCell {
    pub(super) position: Position,
    pub(super) formula: CheckedFormula,
}

/// Finds the formulas within a range without going through all of its cells.
pub(super) struct FormulaGrid<'a> {
    formulas: &'a [FormulaCell],

    /// For each column, the rows with a formula in ascending order, and the index of each formula.
    columns: Vec<Vec<(usize, usize)>>,
}

impl<'a> FormulaGrid<'a> {
    /// Takes the formulas in the order of their rows.
    pub(super) fn new(formulas: &'a [FormulaCell], column_count: usize) -> Self {
        let mut columns = vec![Vec::new(); column_count];
        for (index, cell) in formulas.iter().enumerate() {
            columns[cell.position.column - 1].push((cell.position.row, index));
        }

        Self { formulas, columns }
    }

    /// The indexes of all formulas within the area.
    fn formulas_in(&self, area: Area) -> impl Iterator<Item = usize> + '_ {
        self.columns[area.first.column - 1..area.last.column].iter().flat_map(move |rows| {
            let start = rows.partition_point(|(row, _)| *row < area.first.row);
            let end = rows.partition_point(|(row, _)| *row <= area.last.row);
            rows[start..end].iter().map(|(_, index)| *index)
        })
    }

    /// The indexes of all formulas whose results the formula reads, some of them possibly twice.
    pub(super) fn dependencies_of(&self, index: usize) -> impl Iterator<Item = usize> + '_ {
        self.formulas[index].formula.readings.iter().flat_map(|reading| self.formulas_in(reading.area))
    }

    /// Puts the formulas into an order in which each one comes after those it reads.
    ///
    /// Without one, there are circles, and the answer names the cells of each. This walks along with a
    /// stack of its own, since a column of running totals makes a chain as long as the table.
    pub(super) fn order(&self) -> Result<Vec<usize>, Vec<FormulaIssue>> {
        #[derive(Clone, Copy, PartialEq)]
        enum State {
            New,
            Open,
            Done,
        }

        let mut states = vec![State::New; self.formulas.len()];
        let mut order = Vec::with_capacity(self.formulas.len());
        let mut circles = Vec::new();
        let mut is_in_circle = vec![false; self.formulas.len()];

        for start in 0..self.formulas.len() {
            if states[start] != State::New {
                continue;
            }

            states[start] = State::Open;
            let mut path: Vec<(usize, Box<dyn Iterator<Item = usize> + '_>)> = vec![(start, Box::new(self.dependencies_of(start)))];
            while let Some((index, dependencies)) = path.last_mut() {
                let index = *index;
                let Some(next) = dependencies.next() else {
                    states[index] = State::Done;
                    order.push(index);
                    path.pop();
                    continue;
                };

                match states[next] {
                    State::Done => {},
                    State::New => {
                        states[next] = State::Open;
                        path.push((next, Box::new(self.dependencies_of(next))));
                    },
                    State::Open => {
                        let first = path.iter().position(|(index, _)| *index == next).unwrap_or_default();
                        let circle: Vec<usize> = path[first..].iter().map(|(index, _)| *index).collect();

                        // Cells of one circle often form several, which would only repeat the issue:
                        if circle.iter().all(|index| !is_in_circle[*index]) {
                            circles.push(self.describe_circle(&circle));
                        }

                        for index in circle {
                            is_in_circle[index] = true;
                        }
                    },
                }
            }
        }

        if circles.is_empty() { Ok(order) } else { Err(circles) }
    }

    fn describe_circle(&self, circle: &[usize]) -> FormulaIssue {
        let cells: Vec<Position> = circle.iter().take(MAX_NAMED_CELLS).map(|index| self.formulas[*index].position).collect();
        let first = cells[0];
        Finding::new(FormulaIssueCode::CircularReference, "").with_cells(cells).in_cell(first)
    }
}