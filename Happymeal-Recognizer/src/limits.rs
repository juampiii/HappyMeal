//! The limits a request must respect before its text is recognized.

use crate::recognition::non_blank_lines;

pub const MAX_LINES: usize = 100;
pub const MAX_CHARACTERS: usize = 20_000;

/// A longer line is not an ingredient: it is marked instead of being read.
/// The API accepts no longer name or remark.
pub const MAX_LINE_LENGTH: usize = 200;

#[derive(Debug, PartialEq)]
pub enum LimitError {
    NoLines,
    TooManyLines,
    TooManyCharacters,
}

pub fn check_limits(text: &str) -> Result<(), LimitError> {
    // Characters, not bytes: `text.len()` would count "ñ" twice
    if text.chars().count() > MAX_CHARACTERS {
        return Err(LimitError::TooManyCharacters);
    }

    match non_blank_lines(text).count() {
        0 => Err(LimitError::NoLines),
        count if count > MAX_LINES => Err(LimitError::TooManyLines),
        _ => Ok(()),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rejects_text_without_lines() {
        assert_eq!(check_limits(""), Err(LimitError::NoLines));
        assert_eq!(check_limits(" \n\t\r\n"), Err(LimitError::NoLines));
    }

    #[test]
    fn counts_only_non_blank_lines() {
        let allowed = "sal\n\n".repeat(MAX_LINES);
        let too_many = "sal\n".repeat(MAX_LINES + 1);

        assert_eq!(check_limits(&allowed), Ok(()));
        assert_eq!(check_limits(&too_many), Err(LimitError::TooManyLines));
    }

    #[test]
    fn counts_characters_rather_than_bytes() {
        let allowed = "ñ".repeat(MAX_CHARACTERS);
        let too_long = "ñ".repeat(MAX_CHARACTERS + 1);

        assert_eq!(check_limits(&allowed), Ok(()));
        assert_eq!(check_limits(&too_long), Err(LimitError::TooManyCharacters));
    }
}
