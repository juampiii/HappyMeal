//! Turns a block of text into one structured result per ingredient line.

// The rules, one module per part of a line
mod quantity;
mod remarks;
mod units;

use serde::Serialize;

use crate::limits::MAX_LINE_LENGTH;
use quantity::{Amount, split_quantity};
use remarks::split_remark;
use units::{Measure, measure_from_word};

// Pasted lists often start each line with one of these
const BULLETS: [char; 3] = ['-', '*', '•'];

/// What was understood from one input line.
#[derive(Debug, PartialEq, Serialize)]
pub struct Line {
    /// The original line, untouched.
    pub text: String,
    pub quantity: Option<f64>,
    pub unit: Option<Unit>,
    pub name: Option<String>,
    pub remark: Option<String>,
    pub mark: Option<Mark>,
}

/// Unit codes of the contract.
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "lowercase")]
pub enum Unit {
    G,
    Kg,
    Ml,
    L,
    Ud,
    Cucharadita,
    Cucharada,
    Diente,
    Lata,
}

/// Why a line needs the attention of the user.
#[derive(Clone, Copy, Debug, PartialEq, Serialize)]
#[serde(rename_all = "camelCase")]
pub enum Mark {
    Range,
    VagueAmount,
    UnknownUnit,
    NotUnderstood,
    TooLong,
}

/// The lines of `text` that are not blank, in order.
pub fn non_blank_lines(text: &str) -> impl Iterator<Item = &str> {
    text.lines().filter(|line| !line.trim().is_empty())
}

/// Recognizes every non-blank line of `text`, keeping the order.
pub fn recognize(text: &str) -> Vec<Line> {
    non_blank_lines(text).map(recognize_line).collect()
}

fn recognize_line(text: &str) -> Line {
    // Counted in UTF-16 units, as the API (`string.Length` in C#) counts its limits
    if text.encode_utf16().count() > MAX_LINE_LENGTH {
        return unread_line(text, Mark::TooLong);
    }

    match read_parts(text) {
        Some(parts) => Line {
            text: text.to_owned(),
            quantity: parts.quantity,
            unit: parts.unit,
            name: Some(parts.name.to_owned()),
            remark: parts.remark.map(str::to_owned),
            mark: parts.mark,
        },
        None => unread_line(text, Mark::NotUnderstood),
    }
}

/// A line from which nothing is taken: only its text and the reason.
fn unread_line(text: &str, mark: Mark) -> Line {
    Line {
        text: text.to_owned(),
        quantity: None,
        unit: None,
        name: None,
        remark: None,
        mark: Some(mark),
    }
}

/// The parts found in a line. Name and remark borrow from the line instead of copying it.
struct Parts<'a> {
    quantity: Option<f64>,
    unit: Option<Unit>,
    name: &'a str,
    remark: Option<&'a str>,
    mark: Option<Mark>,
}

/// Reads "quantity, unit, de, name, remark", where only the name is required.
/// Returns `None` when the line is not understood.
fn read_parts(text: &str) -> Option<Parts<'_>> {
    let text = text.trim();
    let text = text.strip_prefix(BULLETS).unwrap_or(text).trim_start();

    let (amount, rest) = split_quantity(text).ok()?;
    let (measure, mut rest) = split_measure(rest, amount);
    let mut unit = match measure {
        Some(Measure::Known(unit)) => Some(unit),
        _ => None,
    };
    // "un cuarto de kilo": a unit may still follow a vague amount
    if measure == Some(Measure::Vague)
        && let (Some(Measure::Known(after_vague)), after_unit) = split_measure(rest, amount)
    {
        unit = Some(after_vague);
        rest = after_unit;
    }
    let (name, remark) = split_remark(rest);

    // "???", "200 g" or "1 1/2 kg" leave nothing that can be a name
    if !name.starts_with(char::is_alphabetic) {
        return None;
    }
    // "una y media" or "docena y media" are amounts the rules cannot add up
    let counted = amount != Amount::Missing || measure.is_some();
    if counted && split_first_word(name).0.eq_ignore_ascii_case("y") {
        return None;
    }

    // A line gets one mark: the first arm that applies
    let mark = match (amount, measure) {
        (Amount::Range, _) => Some(Mark::Range),
        (_, Some(Measure::Vague)) => Some(Mark::VagueAmount),
        (_, Some(Measure::Unknown)) => Some(Mark::UnknownUnit),
        _ => None,
    };
    // A range or a vague amount never becomes a number
    let quantity = match amount {
        Amount::Exact(value) if measure != Some(Measure::Vague) => Some(value),
        _ => None,
    };

    Some(Parts {
        quantity,
        unit,
        name,
        remark,
        mark,
    })
}

/// Separates the unit, or the word in its place, at the start of `text`,
/// and the "de" that may follow it.
fn split_measure(text: &str, amount: Amount) -> (Option<Measure>, &str) {
    let (word, rest) = split_first_word(text);
    let measure = match measure_from_word(word) {
        // "pizca de sal" is vague on its own, but "lata de atún" is only a name
        Some(Measure::Vague) => Measure::Vague,
        Some(measure) if amount != Amount::Missing => measure,
        _ => return (None, text),
    };

    match split_first_word(rest) {
        (de, name) if de.eq_ignore_ascii_case("de") => (Some(measure), name),
        _ => (Some(measure), rest),
    }
}

/// The first word of `text` and what follows it, without the spaces in between.
fn split_first_word(text: &str) -> (&str, &str) {
    match text.split_once(char::is_whitespace) {
        Some((word, rest)) => (word, rest.trim_start()),
        None => (text, ""),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn keeps_every_non_blank_line_in_order_with_its_original_text() {
        let lines = recognize("  200 g de harina \r\n\n   \n2 huevos\n???\n");

        let texts: Vec<&str> = lines.iter().map(|line| line.text.as_str()).collect();
        assert_eq!(texts, ["  200 g de harina ", "2 huevos", "???"]);
    }

    /// Checks a line that must be fully understood.
    fn assert_understood(text: &str, quantity: Option<f64>, unit: Option<Unit>, name: &str) {
        assert_eq!(
            recognize(text),
            [Line {
                text: text.to_owned(),
                quantity,
                unit,
                name: Some(name.to_owned()),
                remark: None,
                mark: None,
            }]
        );
    }

    #[test]
    fn reads_quantity_unit_and_name() {
        assert_understood("200 g de harina", Some(200.0), Some(Unit::G), "harina");
        assert_understood("1,5 litros de agua", Some(1.5), Some(Unit::L), "agua");
        assert_understood(
            "1/2 cucharadita de comino",
            Some(0.5),
            Some(Unit::Cucharadita),
            "comino",
        );
        assert_understood("2 dientes de ajo", Some(2.0), Some(Unit::Diente), "ajo");
        assert_understood(
            "1 lata de tomate triturado",
            Some(1.0),
            Some(Unit::Lata),
            "tomate triturado",
        );
        assert_understood(
            "medio kilo de patatas",
            Some(0.5),
            Some(Unit::Kg),
            "patatas",
        );
        assert_understood("250ml leche", Some(250.0), Some(Unit::Ml), "leche");
        assert_understood("½kg de patatas", Some(0.5), Some(Unit::Kg), "patatas");
        assert_understood("2 lts de leche", Some(2.0), Some(Unit::L), "leche");
        assert_understood("2 cdtas de sal", Some(2.0), Some(Unit::Cucharadita), "sal");
        assert_understood("  200 G DE Harina ", Some(200.0), Some(Unit::G), "Harina");
    }

    #[test]
    fn reads_a_quantity_without_unit() {
        assert_understood("2 huevos", Some(2.0), None, "huevos");
        assert_understood("un pimiento rojo", Some(1.0), None, "pimiento rojo");
        assert_understood("dos calabacines", Some(2.0), None, "calabacines");
    }

    #[test]
    fn keeps_the_whole_name_without_a_quantity() {
        for name in [
            "aceite de oliva",
            "pimienta negra",
            "Ñoquis de patata",
            "lata de atún",
            "de la huerta",
            "zanahorias 🥕",
        ] {
            assert_understood(name, None, None, name);
        }
    }

    #[test]
    fn ignores_a_leading_bullet_but_keeps_it_in_the_text() {
        for text in ["- 200 g de harina", "* 200 g de harina", "•200 g de harina"] {
            assert_understood(text, Some(200.0), Some(Unit::G), "harina");
        }
    }

    /// Checks the fields of a line other than its text, in the order of the contract.
    fn assert_fields(
        text: &str,
        quantity: Option<f64>,
        unit: Option<Unit>,
        name: Option<&str>,
        remark: Option<&str>,
        mark: Option<Mark>,
    ) {
        let expected = Line {
            text: text.to_owned(),
            quantity,
            unit,
            name: name.map(str::to_owned),
            remark: remark.map(str::to_owned),
            mark,
        };

        assert_eq!(recognize(text), [expected]);
    }

    #[test]
    fn marks_ranges_without_a_quantity() {
        for text in [
            "2-3 huevos",
            "2 - 3 huevos",
            "dos o tres huevos",
            "1 a 2 huevos",
        ] {
            assert_fields(text, None, None, Some("huevos"), None, Some(Mark::Range));
        }
    }

    #[test]
    fn marks_vague_amounts_without_a_quantity() {
        let cases = [
            ("pizca de sal", None, "sal"),
            ("2 chorritos de vino", None, "vino"),
            ("un par de huevos", None, "huevos"),
            ("media docena de huevos", None, "huevos"),
            ("un cuarto de kilo de gambas", Some(Unit::Kg), "gambas"),
        ];

        for (text, unit, name) in cases {
            let mark = Some(Mark::VagueAmount);
            assert_fields(text, None, unit, Some(name), None, mark);
        }
    }

    #[test]
    fn marks_unknown_units_and_keeps_the_quantity() {
        let mark = Some(Mark::UnknownUnit);

        assert_fields(
            "2 hojas de laurel",
            Some(2.0),
            None,
            Some("laurel"),
            None,
            mark,
        );
    }

    #[test]
    fn gives_one_mark_in_order_of_priority() {
        for text in ["2-3 ramitas de romero", "2 o 3 pizcas de romero"] {
            assert_fields(text, None, None, Some("romero"), None, Some(Mark::Range));
        }
        assert_fields("2-3 ???", None, None, None, None, Some(Mark::NotUnderstood));
    }

    #[test]
    fn marks_a_line_over_200_characters_and_keeps_all_of_it() {
        let longest = "ñ".repeat(MAX_LINE_LENGTH);
        let too_long = format!("2-3 {longest}");
        // An emoji counts twice, as it does for the API
        let emojis = "🥕".repeat(MAX_LINE_LENGTH / 2 + 1);

        assert_fields(&longest, None, None, Some(&longest), None, None);
        for text in [too_long, emojis] {
            assert_fields(&text, None, None, None, None, Some(Mark::TooLong));
        }
    }

    #[test]
    fn never_panics_or_loses_a_line_whatever_its_pieces() {
        let pieces = [
            "", " ", "-", "•", ",", ".", "/", "1", "½", "un", "o", "mil", "g", "de", "y", "pizca",
            "picada", "al gusto", "ñ", "🥕", "\u{a0}",
        ];

        for first in pieces {
            for second in pieces {
                for third in pieces {
                    for separator in ["", " "] {
                        let text = [first, second, third].join(separator);
                        let expected = usize::from(!text.trim().is_empty());

                        assert_eq!(recognize(&text).len(), expected, "{text:?}");
                    }
                }
            }
        }
    }

    #[test]
    fn marks_what_it_does_not_understand_without_inventing_anything() {
        let odd_lines = [
            "???",
            "42",
            "200 g",
            "2 l de",
            "dos",
            "0 g de sal",
            "1/0 l de leche",
            "2 - huevos",
            "1.000 g de harina",
            "dos mil g de harina",
            "un puñado de",
            "docena y media de huevos",
            "1 1/2 kg de patatas",
            "una y media cucharada de miel",
            "999999999999999999999999 g de arroz",
            "🥕🥕",
            "- ",
            "١ huevo",
        ];

        for text in odd_lines {
            assert_eq!(
                recognize(text),
                [Line {
                    text: text.to_owned(),
                    quantity: None,
                    unit: None,
                    name: None,
                    remark: None,
                    mark: Some(Mark::NotUnderstood),
                }]
            );
        }
    }
}
