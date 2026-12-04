//! Reads the quantity at the start of a line.

use super::split_first_word;
use super::units::{measure_from_word, unit_from_word};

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
];

/// Single characters that stand for a fraction.
const FRACTIONS: &[(char, f64)] = &[('½', 0.5), ('¼', 0.25), ('¾', 0.75)];

/// Words that join the two ends of a range, as a hyphen or a dash does.
const RANGE_WORDS: &[&str] = &["a", "o", "ó"];

/// Ranges that also have a word in front: "entre 2 y 3", "de 2 a 3".
const FRAMED_RANGES: &[(&str, &str)] = &[("entre", "y"), ("de", "a")];

/// What can stand for the second end of a range: "3 o más".
const OPEN_ENDS: &[&str] = &["más", "mas"];

/// Numbers written as words that the rules do not read.
#[rustfmt::skip]
const UNREAD_NUMBER_WORDS: &[&str] = &[
    "trece", "catorce", "quince", "veinte", "veinticinco", "treinta", "cuarenta", "cincuenta",
    "sesenta", "setenta", "ochenta", "noventa", "cien", "ciento", "doscientos", "doscientas",
    "trescientos", "trescientas", "cuatrocientos", "cuatrocientas", "quinientos", "quinientas",
    "seiscientos", "seiscientas", "setecientos", "setecientas", "ochocientos", "ochocientas",
    "novecientos", "novecientas", "mil",
];

// Longer numbers are not kitchen quantities, and the API could not store the extreme ones
const MAX_NUMBER_LENGTH: usize = 9;

/// What a line says about how much.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Amount {
    Missing,
    Exact(f64),
    /// "2-3": neither end is kept, so that no number is chosen for the user.
    Range,
}

/// The text starts with a number that cannot be read, such as "1/0" or "1.000".
/// Guessing a value would be inventing it.
#[derive(Debug, PartialEq)]
pub struct Unreadable;

/// Splits `text` into its amount and what follows.
pub fn split_quantity(text: &str) -> Result<(Amount, &str), Unreadable> {
    let (first_word, _) = split_first_word(text);
    if UNREAD_NUMBER_WORDS.contains(&first_word.to_lowercase().as_str()) {
        return Err(Unreadable);
    }

    let (amount, after) = match split_framed_range(text)? {
        Some(after) => (Amount::Range, after),
        None => {
            let Some((value, after)) = split_number(text)? else {
                return Ok((Amount::Missing, text));
            };
            match skip_range_separator(after).map(split_number).transpose()? {
                Some(Some((_, after_second))) => (Amount::Range, after_second),
                _ => (Amount::Exact(value), after),
            }
        }
    };

    let rest = after.trim_start();
    let (word, _) = split_first_word(rest);
    // "200g": only a unit may be stuck to its number
    let stuck = !after.is_empty() && rest.len() == after.len();
    if stuck && unit_from_word(word).is_none() {
        return Err(Unreadable);
    }
    // "dos mil" is two thousand, and the rules cannot read it
    if word.eq_ignore_ascii_case("mil") {
        return Err(Unreadable);
    }

    Ok((amount, rest))
}

/// What follows a range such as "entre 2 y 3", if `text` starts with one.
fn split_framed_range(text: &str) -> Result<Option<&str>, Unreadable> {
    let (opening, rest) = split_first_word(text);
    let Some(&(_, joiner)) = FRAMED_RANGES
        .iter()
        .find(|(known, _)| opening.eq_ignore_ascii_case(known))
    else {
        return Ok(None);
    };
    let Some((_, after_first)) = split_number(rest)? else {
        return Ok(None);
    };

    let (word, second) = split_first_word(after_first.trim_start());
    if !word.eq_ignore_ascii_case(joiner) {
        return Ok(None);
    }

    Ok(split_number(second)?.map(|(_, after)| after))
}

/// What follows the second end of a range written after the unit,
/// as in "100 g o 150 g", "una cucharada o dos" or "3 o más".
pub fn split_second_end(text: &str) -> Result<Option<&str>, Unreadable> {
    let Some(second) = skip_range_separator(text) else {
        return Ok(None);
    };

    let (word, rest) = split_first_word(second);
    if OPEN_ENDS.contains(&word.to_lowercase().as_str()) {
        return Ok(Some(rest));
    }

    let (amount, rest) = split_quantity(second)?;
    Ok((amount != Amount::Missing).then_some(rest))
}

/// Reads the number at the start of `text`, written with digits, a fraction or a word.
/// `Ok(None)` means that `text` does not start with a number.
fn split_number(text: &str) -> Result<Option<(f64, &str)>, Unreadable> {
    let mut characters = text.chars();
    let Some(first) = characters.next() else {
        return Ok(None);
    };

    if let Some(&(_, value)) = FRACTIONS.iter().find(|(symbol, _)| *symbol == first) {
        return Ok(Some((value, characters.as_str())));
    }

    if first.is_ascii_digit() {
        let end = text
            .find(|c: char| !(c.is_ascii_digit() || matches!(c, ',' | '.' | '/')))
            .unwrap_or(text.len());
        let value = parse_number(&text[..end]).ok_or(Unreadable)?;
        return Ok(Some((value, &text[end..])));
    }

    let end = text
        .find(|c: char| !c.is_alphabetic())
        .unwrap_or(text.len());
    Ok(number_from_word(&text[..end]).map(|value| (value, &text[end..])))
}

/// What follows the hyphen, dash or word that may continue a number into a range.
fn skip_range_separator(text: &str) -> Option<&str> {
    let text = text.trim_start();
    if let Some(rest) = text.strip_prefix(['-', '–']) {
        return Some(rest.trim_start());
    }

    let (word, rest) = split_first_word(text);
    RANGE_WORDS
        .contains(&word.to_lowercase().as_str())
        .then_some(rest)
}

/// Whether `word`, in lower case, could be telling how much.
pub fn is_amount_word(word: &str) -> bool {
    word.contains(char::is_numeric)
        || number_from_word(word).is_some()
        || UNREAD_NUMBER_WORDS.contains(&word)
        || OPEN_ENDS.contains(&word)
        || measure_from_word(word).is_some()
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
        None if may_be_thousands(number) => return None,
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

// In Spanish "1.000" can mean one thousand, but "0.500" and "1.5" cannot
fn may_be_thousands(number: &str) -> bool {
    number.split_once('.').is_some_and(|(whole, decimals)| {
        (1..=3).contains(&whole.len()) && !whole.starts_with('0') && decimals.len() == 3
    })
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
                Ok((Amount::Exact(quantity), "cosas")),
                "{number}"
            );
        }
    }

    #[test]
    fn separates_a_unit_stuck_to_its_number() {
        assert_eq!(
            split_quantity("200g de harina"),
            Ok((Amount::Exact(200.0), "g de harina"))
        );
        assert_eq!(
            split_quantity("½kg de harina"),
            Ok((Amount::Exact(0.5), "kg de harina"))
        );
    }

    #[test]
    fn reads_ranges_without_choosing_a_number() {
        for range in [
            "2-3",
            "2 - 3",
            "2–3",
            "2 a 3",
            "2 ó 3",
            "dos o tres",
            "1/2-1",
            "entre 2 y 3",
            "De dos a tres",
        ] {
            let text = format!("{range} cosas");

            assert_eq!(
                split_quantity(&text),
                Ok((Amount::Range, "cosas")),
                "{range}"
            );
        }
    }

    #[test]
    fn leaves_a_text_without_quantity_as_it_is() {
        assert_eq!(
            split_quantity("aceite de oliva"),
            Ok((Amount::Missing, "aceite de oliva"))
        );
    }

    #[test]
    fn reads_a_point_that_cannot_separate_thousands() {
        for (number, quantity) in [("0.500", 0.5), ("1.50", 1.5), ("1,000", 1.0)] {
            assert_eq!(
                split_quantity(number),
                Ok((Amount::Exact(quantity), "")),
                "{number}"
            );
        }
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
            "2-0",
            "2-x",
            "2x",
            "½x",
            "7up",
            "1.000",
            "250.500",
            "dos mil",
            "2 mil",
            "cien",
            "Quinientos",
            "1234567890",
            "99999999999999999999999999999999999999",
        ];

        for number in unreadable {
            assert_eq!(split_quantity(number), Err(Unreadable), "{number}");
        }
    }
}
