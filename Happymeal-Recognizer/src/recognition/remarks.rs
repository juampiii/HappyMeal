//! Separates the remark that follows a name, such as "picada" or "al gusto".

/// Words that start a remark, without their ending: "picad" covers "picada" and "picados".
const REMARK_STEMS: &[&str] = &[
    "cortad", "derretid", "fundid", "laminad", "madur", "pelad", "picad", "rallad", "trocead",
];

const ENDINGS: &[&str] = &["o", "a", "os", "as"];

/// Expressions that start a remark. "para" alone does not: "nata para cocinar" is a name.
const REMARK_PHRASES: &[&str] = &[
    "al gusto",
    "para acompañar",
    "para adornar",
    "para decorar",
    "para espolvorear",
    "para servir",
];

/// Names that contain one of the words above, as the word before it and the word itself.
const NAMES_WITH_REMARK_WORD: &[(&str, &str)] = &[("carne", "picada"), ("pan", "rallado")];

/// Splits `text` into name and remark. The remark starts at the first comma, parenthesis,
/// remark word or remark expression, and runs to the end. A word or expression cannot
/// start it if it is the first word.
pub fn split_remark(text: &str) -> (&str, Option<&str>) {
    // Where the first word that starts a remark is, looking from the second word on
    let word_start = text
        .char_indices()
        .filter(|(_, c)| c.is_whitespace())
        .map(|(at, c)| at + c.len_utf8())
        .find(|&at| starts_remark(&text[..at], &text[at..]));

    // The earliest of those there are, so that nothing inside parentheses is split
    let starts = [word_start, find_comma(text), text.find('(')];
    let Some(start) = starts.into_iter().flatten().min() else {
        return (text, None);
    };

    let (name, remark) = text.split_at(start);
    let remark = remark.trim_start_matches(|c: char| c == ',' || c.is_whitespace());

    (
        name.trim_end(),
        Some(remark).filter(|remark| !remark.is_empty()),
    )
}

/// The first comma that is not a decimal one, as in "1,5".
fn find_comma(text: &str) -> Option<usize> {
    text.match_indices(',').map(|(at, _)| at).find(|&at| {
        let digit_before = text[..at].ends_with(|c: char| c.is_ascii_digit());
        let digit_after = text[at + 1..].starts_with(|c: char| c.is_ascii_digit());
        !(digit_before && digit_after)
    })
}

/// Whether a remark starts at the beginning of `rest`, given the text `before` it.
fn starts_remark(before: &str, rest: &str) -> bool {
    let rest = rest.to_lowercase();
    let is_phrase = REMARK_PHRASES.iter().any(|phrase| {
        rest.strip_prefix(phrase)
            .is_some_and(|after| !after.starts_with(char::is_alphabetic))
    });

    let word = bare_word(rest.split_whitespace().next());
    let is_word = REMARK_STEMS.iter().any(|stem| {
        word.strip_prefix(stem)
            .is_some_and(|ending| ENDINGS.contains(&ending))
    });

    let previous = bare_word(before.split_whitespace().next_back()).to_lowercase();
    let is_part_of_name = NAMES_WITH_REMARK_WORD.contains(&(previous.as_str(), word));

    is_phrase || (is_word && !is_part_of_name)
}

/// The word without the punctuation around it, or nothing.
fn bare_word(word: Option<&str>) -> &str {
    word.unwrap_or_default()
        .trim_matches(|c: char| !c.is_alphabetic())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn starts_the_remark_at_a_word_an_expression_or_a_comma() {
        let cases = [
            ("tomates maduros", "tomates", "maduros"),
            (
                "cebolla, cortada en juliana",
                "cebolla",
                "cortada en juliana",
            ),
            (
                "cebolla cortada en juliana",
                "cebolla",
                "cortada en juliana",
            ),
            ("cebolla pelada y picada", "cebolla", "pelada y picada"),
            ("tomates Maduros, en rama", "tomates", "Maduros, en rama"),
            ("perejil , picado.", "perejil", "picado."),
            ("carne de cerdo picada", "carne de cerdo", "picada"),
            ("carne picada, al gusto", "carne picada", "al gusto"),
            ("pan para servir", "pan", "para servir"),
            ("sal Al Gusto", "sal", "Al Gusto"),
            ("tomate (muy maduro)", "tomate", "(muy maduro)"),
            ("queso (curado, rallado)", "queso", "(curado, rallado)"),
        ];

        for (text, name, remark) in cases {
            assert_eq!(split_remark(text), (name, Some(remark)), "{text}");
        }
        assert_eq!(split_remark("sal,"), ("sal", None));
    }

    #[test]
    fn leaves_names_whole() {
        for name in [
            "carne picada",
            "Carne Picada de ternera",
            "pan rallado",
            "pimentón dulce",
            "tomate triturado",
            "leche 1,5% de grasa",
            "picada",
            "nata para cocinar",
            "sal al gustillo",
        ] {
            assert_eq!(split_remark(name), (name, None), "{name}");
        }
    }
}
