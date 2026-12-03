//! Turns a block of text into one structured result per ingredient line.

// The rules, one module per part of a line
mod quantity;
mod units;

use serde::Serialize;

use quantity::split_quantity;
use units::unit_from_word;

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
    let line = Line {
        text: text.to_owned(),
        quantity: None,
        unit: None,
        name: None,
        remark: None,
        mark: None,
    };

    // `..line` takes the remaining fields from the empty line above
    match read_parts(text) {
        Some(parts) => Line {
            quantity: parts.quantity,
            unit: parts.unit,
            name: Some(parts.name.to_owned()),
            ..line
        },
        None => Line {
            mark: Some(Mark::NotUnderstood),
            ..line
        },
    }
}

/// The parts found in a line. The name borrows from the line instead of copying it.
struct Parts<'a> {
    quantity: Option<f64>,
    unit: Option<Unit>,
    name: &'a str,
}

/// Reads "quantity, unit, de, name", where only the name is required.
/// Returns `None` when the line is not understood.
fn read_parts(text: &str) -> Option<Parts<'_>> {
    let (quantity, rest) = split_quantity(text.trim())?;

    // A unit is only looked for after a quantity: otherwise the whole line is the name
    let (unit, name) = match quantity {
        Some(_) => split_unit(rest),
        None => (None, rest),
    };

    // "???", "200 g" or "1 1/2 kg" leave nothing that can be a name
    if !name.starts_with(char::is_alphabetic) {
        return None;
    }
    // "una y media" has a quantity the rules cannot add up
    if quantity.is_some() && split_first_word(name).0.eq_ignore_ascii_case("y") {
        return None;
    }

    Some(Parts {
        quantity,
        unit,
        name,
    })
}

/// Separates the unit at the start of `text`, and the "de" that may follow it.
fn split_unit(text: &str) -> (Option<Unit>, &str) {
    let (word, rest) = split_first_word(text);
    let Some(unit) = unit_from_word(word) else {
        return (None, text);
    };

    match split_first_word(rest) {
        (de, name) if de.eq_ignore_ascii_case("de") => (Some(unit), name),
        _ => (Some(unit), rest),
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
    fn marks_what_it_does_not_understand_without_inventing_anything() {
        let odd_lines = [
            "???",
            "42",
            "200 g",
            "2 l de",
            "dos",
            "0 g de sal",
            "1/0 l de leche",
            "2-3 dientes de ajo",
            "2 - 3 huevos",
            "1 1/2 kg de patatas",
            "una y media cucharada de miel",
            "999999999999999999999999 g de arroz",
            "🥕🥕",
            "- 200 g de harina",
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
