//! The example lines of the story, recognized as one pasted text.

use happymeal_recognizer::recognition::{Line, Mark, Unit, recognize};

/// Line, quantity, unit, name, remark and mark.
type Example = (
    &'static str,
    Option<f64>,
    Option<Unit>,
    &'static str,
    Option<&'static str>,
    Option<Mark>,
);

// A copy of the table in `docs/stories/37/ingredient-examples.md`, in the same order.
// The tests are built with the folder of the service alone, so they cannot read that file.
const EXAMPLES: [Example; 30] = [
    (
        "200 g de harina",
        Some(200.0),
        Some(Unit::G),
        "harina",
        None,
        None,
    ),
    (
        "500 gramos de carne picada",
        Some(500.0),
        Some(Unit::G),
        "carne picada",
        None,
        None,
    ),
    (
        "1 kg de patatas",
        Some(1.0),
        Some(Unit::Kg),
        "patatas",
        None,
        None,
    ),
    (
        "250 ml de leche",
        Some(250.0),
        Some(Unit::Ml),
        "leche",
        None,
        None,
    ),
    (
        "1 l de caldo de pollo",
        Some(1.0),
        Some(Unit::L),
        "caldo de pollo",
        None,
        None,
    ),
    (
        "1,5 litros de agua",
        Some(1.5),
        Some(Unit::L),
        "agua",
        None,
        None,
    ),
    (
        "1.5 kg de tomates maduros",
        Some(1.5),
        Some(Unit::Kg),
        "tomates",
        Some("maduros"),
        None,
    ),
    (
        "2 cucharadas de aceite de oliva",
        Some(2.0),
        Some(Unit::Cucharada),
        "aceite de oliva",
        None,
        None,
    ),
    (
        "1 cucharadita de pimentón dulce",
        Some(1.0),
        Some(Unit::Cucharadita),
        "pimentón dulce",
        None,
        None,
    ),
    (
        "1/2 cucharadita de comino",
        Some(0.5),
        Some(Unit::Cucharadita),
        "comino",
        None,
        None,
    ),
    (
        "1/4 l de nata para cocinar",
        Some(0.25),
        Some(Unit::L),
        "nata para cocinar",
        None,
        None,
    ),
    ("2 huevos", Some(2.0), None, "huevos", None, None),
    ("3 zanahorias", Some(3.0), None, "zanahorias", None, None),
    (
        "un pimiento rojo",
        Some(1.0),
        None,
        "pimiento rojo",
        None,
        None,
    ),
    (
        "dos calabacines",
        Some(2.0),
        None,
        "calabacines",
        None,
        None,
    ),
    (
        "media cebolla picada",
        Some(0.5),
        None,
        "cebolla",
        Some("picada"),
        None,
    ),
    (
        "1 cebolla, cortada en juliana",
        Some(1.0),
        None,
        "cebolla",
        Some("cortada en juliana"),
        None,
    ),
    (
        "100 g de queso rallado",
        Some(100.0),
        Some(Unit::G),
        "queso",
        Some("rallado"),
        None,
    ),
    (
        "50 g de mantequilla derretida",
        Some(50.0),
        Some(Unit::G),
        "mantequilla",
        Some("derretida"),
        None,
    ),
    (
        "2 dientes de ajo",
        Some(2.0),
        Some(Unit::Diente),
        "ajo",
        None,
        None,
    ),
    (
        "1 lata de tomate triturado",
        Some(1.0),
        Some(Unit::Lata),
        "tomate triturado",
        None,
        None,
    ),
    ("sal al gusto", None, None, "sal", Some("al gusto"), None),
    ("pimienta negra", None, None, "pimienta negra", None, None),
    (
        "perejil fresco para decorar",
        None,
        None,
        "perejil fresco",
        Some("para decorar"),
        None,
    ),
    ("aceite de oliva", None, None, "aceite de oliva", None, None),
    (
        "2-3 dientes de ajo",
        None,
        Some(Unit::Diente),
        "ajo",
        None,
        Some(Mark::Range),
    ),
    (
        "un puñado de nueces",
        None,
        None,
        "nueces",
        None,
        Some(Mark::VagueAmount),
    ),
    (
        "una pizca de nuez moscada",
        None,
        None,
        "nuez moscada",
        None,
        Some(Mark::VagueAmount),
    ),
    (
        "un chorrito de vino blanco",
        None,
        None,
        "vino blanco",
        None,
        Some(Mark::VagueAmount),
    ),
    (
        "1 ramita de romero",
        Some(1.0),
        None,
        "romero",
        None,
        Some(Mark::UnknownUnit),
    ),
];

/// At least 80% of the lines must be fully correct.
const REQUIRED: usize = 24;

#[test]
fn recognizes_the_examples_of_the_story() {
    let text = EXAMPLES.map(|example| example.0).join("\n");

    let lines = recognize(&text);

    assert_eq!(lines.len(), EXAMPLES.len());
    let mut differences = Vec::new();
    for ((text, quantity, unit, name, remark, mark), line) in EXAMPLES.into_iter().zip(lines) {
        let expected = Line {
            text: text.to_owned(),
            quantity,
            unit,
            name: Some(name.to_owned()),
            remark: remark.map(str::to_owned),
            mark,
        };
        if line != expected {
            differences.push(format!("expected {expected:?}\n     got {line:?}"));
        }
    }

    let correct = EXAMPLES.len() - differences.len();
    let report = format!("{correct} of 30 fully correct\n{}", differences.join("\n"));
    println!("{report}");
    assert!(correct >= REQUIRED, "{report}");
}
