//! Turns a block of text into one structured result per ingredient line.

// The rules, one module per part of a line
mod quantity;
mod remarks;
mod units;

use serde::Serialize;

use crate::limits::MAX_LINE_LENGTH;
use quantity::{Amount, is_amount_word, split_quantity, split_second_end};
use remarks::split_remark;
use units::{Measure, measure_from_word};

// Pasted lists often start each line with one of these
const BULLETS: [char; 3] = ['-', '*', '•'];

// "o dos" offers another amount, and "y media" adds to the one already read
const ALTERNATIVE_WORDS: &[&str] = &["o", "ó", "u"];
const FRACTION_WORDS: &[&str] = &["medio", "media", "cuarto"];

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

    let (mut amount, rest) = split_quantity(text).ok()?;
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
    // "100 g o 150 g": the second end comes after the unit
    let counted = amount != Amount::Missing || measure.is_some();
    if counted && let Some(after_second) = split_second_end(rest).ok()? {
        amount = Amount::Range;
        let (second_measure, after_unit) = split_measure(after_second, amount);
        if let Some(Measure::Known(second_unit)) = second_measure {
            unit = unit.or(Some(second_unit));
        }
        rest = skip_de(after_unit);
    }
    let (name, remark) = split_remark(rest);

    // "???", "200 g" or "1 1/2 kg" leave nothing that can be a name
    if !name.starts_with(char::is_alphabetic) {
        return None;
    }
    // "una cebolla o dos" or "2 cebollas y media grandes": more is said about how much
    // anywhere after the amount, so no number is safe
    let starts_with_measure = measure_from_word(split_first_word(text).0).is_some();
    if (counted && (offers_another_amount(rest) || adds_a_fraction(rest)))
        // "kilo y medio de patatas"
        || (starts_with_measure && adds_a_fraction(text))
    {
        return None;
    }
    // "200 g o al gusto" leaves no name, and "docena y pico" cannot be added up
    let first_word = split_first_word(name).0.to_lowercase();
    if ALTERNATIVE_WORDS.contains(&first_word.as_str()) || (counted && first_word == "y") {
        return None;
    }
    // In "200 g, harina" the unit was not read, and it is not a name
    if counted && measure_from_word(name).is_some() {
        return None;
    }
    // A number left over is an amount the rules did not read: "harina 200 g", "2 x 400 g".
    // After a quantity, a remark may have its own: "cortado en 8 trozos".
    let unread_in_remark = amount == Amount::Missing && remark.is_some_and(has_a_number);
    if has_a_number(name) || unread_in_remark {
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
    // "3/4 de litro": after an amount, "de" may also come before the measure.
    // With no measure behind it, as in "2 de ajo", the text stays as it is.
    let after_de = skip_de(text);
    let de_before_measure =
        amount != Amount::Missing && measure_from_word(split_first_word(after_de).0).is_some();
    let (word, rest) = split_first_word(if de_before_measure { after_de } else { text });
    let measure = match measure_from_word(word) {
        // "pizca de sal" is vague on its own, but "lata de atún" is only a name
        Some(Measure::Vague) => Measure::Vague,
        Some(measure) if amount != Amount::Missing => measure,
        _ => return (None, text),
    };

    (Some(measure), skip_de(rest))
}

/// `text` without the "de" it may start with.
fn skip_de(text: &str) -> &str {
    match split_first_word(text) {
        (de, rest) if de.eq_ignore_ascii_case("de") => rest,
        _ => text,
    }
}

/// The words of `text` in lower case, without spaces or punctuation.
fn bare_words(text: &str) -> Vec<String> {
    text.to_lowercase()
        .split(|c: char| !c.is_alphanumeric())
        .filter(|word| !word.is_empty())
        .map(str::to_owned)
        .collect()
}

/// Whether an "o" is followed, anywhere later, by something that tells how much.
/// "pollo o pavo" is not: it offers another ingredient.
fn offers_another_amount(text: &str) -> bool {
    bare_words(text)
        .iter()
        .skip_while(|word| !ALTERNATIVE_WORDS.contains(&word.as_str()))
        .skip(1)
        .any(|word| is_amount_word(word))
}

/// Whether `text` has "y medio", "y media", "y cuarto" or "y" and a number.
fn adds_a_fraction(text: &str) -> bool {
    bare_words(text).windows(2).any(|pair| {
        pair[0] == "y"
            && (FRACTION_WORDS.contains(&pair[1].as_str()) || pair[1].contains(char::is_numeric))
    })
}

/// Whether a word of `text` has a number. Percentages, as in "70 %", are not amounts.
fn has_a_number(text: &str) -> bool {
    text.replace(" %", "%")
        .split_whitespace()
        .any(|word| word.contains(char::is_numeric) && !word.contains('%'))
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
    fn marks_a_range_written_after_the_unit() {
        let cases = [
            ("2 ó 3 dientes de ajo", Some(Unit::Diente), "ajo"),
            (
                "1 cucharada o dos de azúcar",
                Some(Unit::Cucharada),
                "azúcar",
            ),
            ("100 g o 150 g de azúcar", Some(Unit::G), "azúcar"),
            ("100 g - 150 g de azúcar", Some(Unit::G), "azúcar"),
            ("2 kg a 3 kg de patatas", Some(Unit::Kg), "patatas"),
            ("100 g o más de azúcar", Some(Unit::G), "azúcar"),
            ("3 o más tomates", None, "tomates"),
            ("entre 2 y 3 huevos", None, "huevos"),
            ("de 2 a 3 huevos", None, "huevos"),
        ];

        for (text, unit, name) in cases {
            assert_fields(text, None, unit, Some(name), None, Some(Mark::Range));
        }
    }

    #[test]
    fn marks_amounts_it_would_otherwise_leave_in_the_name() {
        for text in [
            "1 cebolla y media",
            "un huevo y medio",
            "1 cebolla y media, picada",
            "1 cebolla picada y media",
            "2 kilos de patatas y cuarto",
            "200 g, harina",
            "200 g,harina",
            "unos 200 g de harina",
            "harina 200 g",
            "harina, 200 g",
            "harina (200 g)",
            "harina ½ kg",
            "2 x 400 g de tomate",
            "2 huevos o 3",
            "cien gramos de harina",
        ] {
            assert_fields(text, None, None, None, None, Some(Mark::NotUnderstood));
        }
    }

    #[test]
    fn never_keeps_a_quantity_when_more_is_said_about_the_amount() {
        for text in [
            "una cebolla o dos",
            "1 cebolla o dos",
            "un diente de ajo o dos",
            "1 cucharada de azúcar o dos",
            "2 tomates o tres",
            "2 huevos ó tres",
            "siete u ocho huevos",
            "2 tomates o más",
            "200 g de harina o más",
            "1 kilo o kilo y medio de patatas",
            "1 cebolla, o dos",
            "1 cebolla (o dos)",
            "2 tomates maduros o quizá tres",
            "200 g o al gusto de queso",
            "2 cebollas y media grandes",
            "1 cebolla y media grande",
            "un huevo y medio batido",
            "1 kg de patatas y medio aprox",
            "1 cebolla y media aproximadamente",
            "1 cebolla y media o dos",
            "1 cebolla, picada y ½",
            "2 huevos y medio limón",
            "kilo y medio de patatas",
        ] {
            assert_fields(text, None, None, None, None, Some(Mark::NotUnderstood));
        }
    }

    #[test]
    fn keeps_a_quantity_with_an_alternative_ingredient() {
        assert_understood(
            "1 kg de pollo o pavo",
            Some(1.0),
            Some(Unit::Kg),
            "pollo o pavo",
        );
        assert_understood(
            "1 pimiento rojo o verde",
            Some(1.0),
            None,
            "pimiento rojo o verde",
        );
        assert_understood("pollo o pavo", None, None, "pollo o pavo");
        assert_understood(
            "100 g de chocolate 70 % cacao",
            Some(100.0),
            Some(Unit::G),
            "chocolate 70 % cacao",
        );
    }

    #[test]
    fn does_not_mark_names_that_only_look_like_amounts() {
        for name in [
            "chocolate 70% cacao",
            "pollo a la plancha",
            "de la huerta",
            "arroz y medio limón",
        ] {
            assert_understood(name, None, None, name);
        }
        assert_understood(
            "2 filetes a la plancha",
            Some(2.0),
            None,
            "filetes a la plancha",
        );
        assert_fields(
            "1 pollo, cortado en 8 trozos",
            Some(1.0),
            None,
            Some("pollo"),
            Some("cortado en 8 trozos"),
            None,
        );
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
    fn reads_a_unit_after_de() {
        let cases = [
            ("3/4 de litro de leche", 0.75, Unit::L, "leche"),
            ("1/2 de kilo de carne", 0.5, Unit::Kg, "carne"),
            ("¾ de kg de harina", 0.75, Unit::Kg, "harina"),
            ("1/4 de cucharadita de sal", 0.25, Unit::Cucharadita, "sal"),
            ("1/2 DE l. de caldo", 0.5, Unit::L, "caldo"),
        ];

        for (text, quantity, unit, name) in cases {
            assert_understood(text, Some(quantity), Some(unit), name);
        }
        assert_fields(
            "2-3 de kilo de patatas",
            None,
            Some(Unit::Kg),
            Some("patatas"),
            None,
            Some(Mark::Range),
        );
    }

    #[test]
    fn marks_an_unknown_or_vague_measure_after_de() {
        let unknown = Some(Mark::UnknownUnit);
        assert_fields(
            "1/2 de taza de arroz",
            Some(0.5),
            None,
            Some("arroz"),
            None,
            unknown,
        );
        let vague = Some(Mark::VagueAmount);
        assert_fields(
            "1/2 de docena de huevos",
            None,
            None,
            Some("huevos"),
            None,
            vague,
        );
    }

    #[test]
    fn keeps_a_de_that_no_measure_follows() {
        assert_understood("2 de ajo", Some(2.0), None, "de ajo");
        assert_understood("de kilo", None, None, "de kilo");
    }

    #[test]
    fn marks_cubic_centimetres_as_an_unknown_unit() {
        for text in [
            "200 cc de leche",
            "200 c.c. de leche",
            "200 CC. de leche",
            "200 c.c de leche",
            "200 de cc de leche",
        ] {
            let mark = Some(Mark::UnknownUnit);
            assert_fields(text, Some(200.0), None, Some("leche"), None, mark);
        }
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
