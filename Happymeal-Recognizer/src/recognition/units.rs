//! Which words name a unit.

use super::Unit;

/// The accepted spellings of each unit, in lower case and without the final dot.
const SPELLINGS: &[(Unit, &[&str])] = &[
    (Unit::G, &["g", "gr", "grs", "gramo", "gramos"]),
    (
        Unit::Kg,
        &["kg", "kgs", "kilo", "kilos", "kilogramo", "kilogramos"],
    ),
    (Unit::Ml, &["ml", "mililitro", "mililitros"]),
    (Unit::L, &["l", "lt", "litro", "litros"]),
    (Unit::Ud, &["ud", "uds", "unidad", "unidades"]),
    (
        Unit::Cucharadita,
        &["cucharadita", "cucharaditas", "cdta", "cdita", "cditas"],
    ),
    (Unit::Cucharada, &["cucharada", "cucharadas", "cda", "cdas"]),
    (Unit::Diente, &["diente", "dientes"]),
    (Unit::Lata, &["lata", "latas"]),
];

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
    fn does_not_take_other_words_for_units() {
        for word in ["", ".", "de", "huevos", "ramita", "gambas", "g.."] {
            assert_eq!(unit_from_word(word), None, "{word}");
        }
    }
}
