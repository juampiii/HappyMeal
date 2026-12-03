//! Reads the quantity at the start of a line.

use super::split_first_word;
use super::units::unit_from_word;

/// Words, and single characters, that stand for a number.
const NUMBER_WORDS: &[(&str, f64)] = &[
    ("un", 1.0),
    ("una", 1.0),
    ("uno", 1.0),
    ("dos", 2.0),
    ("tres", 3.0),
    ("cuatro", 4.0),
    ("cinco", 5.0),
    ("seis", 6.0),
    ("siete", 7.0),
    ("ocho", 8.0),
    ("nueve", 9.0),
    ("diez", 10.0),
    ("once", 11.0),
    ("doce", 12.0),
    ("media", 0.5),
    ("medio", 0.5),
    ("½", 0.5),
    ("¼", 0.25),
    ("¾", 0.75),
];

// Longer numbers are not kitchen quantities, and the API could not store the extreme ones
const MAX_NUMBER_LENGTH: usize = 9;

/// Splits `text` into its quantity, if it starts with one, and what follows.
///
/// Returns `None` when it starts with a number that cannot be read, such as "1/0",
/// because guessing a value would be inventing it.
pub fn split_quantity(text: &str) -> Option<(Option<f64>, &str)> {
    let (word, rest) = split_first_word(text);

    if !word.starts_with(|c: char| c.is_ascii_digit()) {
        return Some(match number_from_word(word) {
            Some(quantity) => (Some(quantity), rest),
            None => (None, text),
        });
    }

    let number_end = word
        .find(|c: char| !(c.is_ascii_digit() || matches!(c, ',' | '.' | '/')))
        .unwrap_or(word.len());
    let (number, suffix) = word.split_at(number_end);
    let quantity = parse_number(number)?;

    match suffix {
        "" => Some((Some(quantity), rest)),
        // "200g": only a unit may be stuck to its number
        _ if unit_from_word(suffix).is_some() => {
            Some((Some(quantity), text[number_end..].trim_start()))
        }
        _ => None,
    }
}

fn number_from_word(word: &str) -> Option<f64> {
    let word = word.to_lowercase();

    NUMBER_WORDS
        .iter()
        .find(|(known, _)| *known == word)
        .map(|&(_, value)| value)
}

/// Reads "2", "1,5", "1.5" or "1/2". The result is always finite and greater than zero.
fn parse_number(number: &str) -> Option<f64> {
    if number.len() > MAX_NUMBER_LENGTH {
        return None;
    }

    let value = match number.split_once('/') {
        Some((numerator, denominator)) => parse_digits(numerator)? / parse_digits(denominator)?,
        None => match number.split_once([',', '.']) {
            Some((whole, decimals)) => {
                parse_digits(whole)?;
                parse_digits(decimals)?;
                number.replace(',', ".").parse().ok()?
            }
            None => parse_digits(number)?,
        },
    };

    // Dividing by zero gives infinity or "not a number" instead of failing
    (value.is_finite() && value > 0.0).then_some(value)
}

// `str::parse` alone would also accept "inf", "1e5" or "+1"
fn parse_digits(digits: &str) -> Option<f64> {
    if !digits.bytes().all(|byte| byte.is_ascii_digit()) {
        return None;
    }

    // An empty string passes the check above, and fails here
    digits.parse().ok()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_digits_decimals_fractions_and_words() {
        let cases = [
            ("2", 2.0),
            ("1,5", 1.5),
            ("1.5", 1.5),
            ("0,25", 0.25),
            ("1/2", 0.5),
            ("1/4", 0.25),
            ("½", 0.5),
            ("un", 1.0),
            ("Una", 1.0),
            ("uno", 1.0),
            ("DOS", 2.0),
            ("doce", 12.0),
            ("media", 0.5),
            ("medio", 0.5),
        ];

        for (number, quantity) in cases {
            let text = format!("{number} cosas");

            assert_eq!(
                split_quantity(&text),
                Some((Some(quantity), "cosas")),
                "{number}"
            );
        }
    }

    #[test]
    fn separates_a_unit_stuck_to_its_number() {
        assert_eq!(
            split_quantity("200g de harina"),
            Some((Some(200.0), "g de harina"))
        );
    }

    #[test]
    fn leaves_a_text_without_quantity_as_it_is() {
        assert_eq!(
            split_quantity("aceite de oliva"),
            Some((None, "aceite de oliva"))
        );
    }

    #[test]
    fn refuses_numbers_it_cannot_read() {
        let unreadable = [
            "0",
            "0,0",
            "1/0",
            "0/0",
            "1/",
            "1/2/3",
            "1,5/2",
            "1.",
            "1,2,3",
            "1e5",
            "2-3",
            "2x",
            "7up",
            "1234567890",
            "99999999999999999999999999999999999999",
        ];

        for number in unreadable {
            assert_eq!(split_quantity(number), None, "{number}");
        }
    }
}
