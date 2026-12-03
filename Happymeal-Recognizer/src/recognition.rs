//! Turns a block of text into one structured result per ingredient line.

use serde::Serialize;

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

// There are no rules yet, so no line is understood.
fn recognize_line(text: &str) -> Line {
    Line {
        text: text.to_owned(),
        quantity: None,
        unit: None,
        name: None,
        remark: None,
        mark: Some(Mark::NotUnderstood),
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

    #[test]
    fn marks_a_line_as_not_understood_without_inventing_anything() {
        let lines = recognize("2 huevos");

        assert_eq!(
            lines,
            [Line {
                text: "2 huevos".to_owned(),
                quantity: None,
                unit: None,
                name: None,
                remark: None,
                mark: Some(Mark::NotUnderstood),
            }]
        );
    }
}
