//! Which words name a unit, or stand where a unit would.

use super::Unit;

/// The accepted spellings of each unit, in lower case and without the final dot.
const SPELLINGS: &[(Unit, &[&str])] = &[
    (Unit::G, &["g", "gr", "grs", "gramo", "gramos"]),
    (
        Unit::Kg,
        &["kg", "kgs", "kilo", "kilos", "kilogramo", "kilogramos"],
    ),
    (Unit::Ml, &["ml", "mililitro", "mililitros"]),
    (Unit::L, &["l", "lt", "lts", "litro", "litros"]),
    (Unit::Ud, &["ud", "uds", "unidad", "unidades"]),
    (
        Unit::Cucharadita,
        &[
            "cucharadita",
            "cucharaditas",
            "cdta",
            "cdtas",
            "cdita",
            "cditas",
        ],
    ),
    (Unit::Cucharada, &["cucharada", "cucharadas", "cda", "cdas"]),
    (Unit::Diente, &["diente", "dientes"]),
    (Unit::Lata, &["lata", "latas"]),
];

/// Units the application does not have.
#[rustfmt::skip]
const UNKNOWN_UNITS: &[&str] = &[
    "bote", "botes", "copa", "copas", "hoja", "hojas", "loncha", "lonchas",
    // Cubic centimetres: not a unit of the application, and not turned into "ml"
    "c.c", "c.c.", "cc", "cc.",
    "manojo", "manojos", "paquete", "paquetes", "rama", "ramas", "ramita", "ramitas",
    "rodaja", "rodajas", "sobre", "sobres", "taza", "tazas", "trozo", "trozos",
    "vaso", "vasos",
];

/// Amounts that are not turned into a number.
#[rustfmt::skip]
const VAGUE_AMOUNTS: &[&str] = &[
    "chorrito", "chorritos", "chorro", "chorros", "cuarto", "cuartos", "docena", "docenas",
    "par", "pares", "pellizco", "pellizcos", "pizca", "pizcas", "poco", "poquito",
    "puñadito", "puñaditos", "puñado", "puñados",
];

/// What can stand between the quantity and the name.
#[derive(Clone, Copy, Debug, PartialEq)]
pub enum Measure {
    Known(Unit),
    Unknown,
    Vague,
}

/// The kind of measure that `word` is, if it is one.
pub fn measure_from_word(word: &str) -> Option<Measure> {
    if let Some(unit) = unit_from_word(word) {
        return Some(Measure::Known(unit));
    }

    let word = word.to_lowercase();
    if UNKNOWN_UNITS.contains(&word.as_str()) {
        Some(Measure::Unknown)
    } else if VAGUE_AMOUNTS.contains(&word.as_str()) {
        Some(Measure::Vague)
    } else {
        None
    }
}

/// The unit that `word` names, whatever its case. "gr." is read as "gr".
pub fn unit_from_word(word: &str) -> Option<Unit> {
    let word = word.strip_suffix('.').unwrap_or(word).to_lowercase();

    SPELLINGS
        .iter()
        .find(|(_, spellings)| spellings.contains(&word.as_str()))
        .map(|&(unit, _)| unit)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reads_plurals_abbreviations_and_any_case() {
        let cases = [
            ("g", Unit::G),
            ("Gramos", Unit::G),
            ("gr.", Unit::G),
            ("KG", Unit::Kg),
            ("kilos", Unit::Kg),
            ("ml", Unit::Ml),
            ("mililitros", Unit::Ml),
            ("L", Unit::L),
            ("litros", Unit::L),
            ("lts", Unit::L),
            ("cdtas", Unit::Cucharadita),
            ("unidades", Unit::Ud),
            ("cucharaditas", Unit::Cucharadita),
            ("cda", Unit::Cucharada),
            ("Cucharadas", Unit::Cucharada),
            ("dientes", Unit::Diente),
            ("latas", Unit::Lata),
        ];

        for (word, unit) in cases {
            assert_eq!(unit_from_word(word), Some(unit), "{word}");
        }
    }

    #[test]
    fn tells_unknown_units_from_vague_amounts() {
        assert_eq!(measure_from_word("KG"), Some(Measure::Known(Unit::Kg)));
        assert_eq!(measure_from_word("Ramita"), Some(Measure::Unknown));
        assert_eq!(measure_from_word("PUÑADO"), Some(Measure::Vague));
        assert_eq!(measure_from_word("huevos"), None);
    }

    #[test]
    fn does_not_take_other_words_for_units() {
        for word in ["", ".", "de", "huevos", "ramita", "gambas", "g.."] {
            assert_eq!(unit_from_word(word), None, "{word}");
        }
    }
}
