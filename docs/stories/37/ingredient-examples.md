# 37 · Example ingredient lines for validation

**Story:** [story.en.md](story.en.md)
**Origin:** Written by Claude at the user's request on 2026-12-03. These are invented examples of
Spanish home cooking, **not** lines taken from the household's recipes.
**Status:** Pending the user's review

A line is **fully correct** when quantity, unit, ingredient name, remark and mark all match
this table, without any correction. At least 80% (24 of 30) must be fully correct.

"—" means empty. A marked line keeps its original text and gets no invented number.

| # | Line | Quantity | Unit | Ingredient | Remark | Marked |
|---|------|----------|------|------------|--------|--------|
| 1 | 200 g de harina | 200 | gram | harina | — | No |
| 2 | 500 gramos de carne picada | 500 | gram | carne picada | — | No |
| 3 | 1 kg de patatas | 1 | kilogram | patatas | — | No |
| 4 | 250 ml de leche | 250 | millilitre | leche | — | No |
| 5 | 1 l de caldo de pollo | 1 | litre | caldo de pollo | — | No |
| 6 | 1,5 litros de agua | 1.5 | litre | agua | — | No |
| 7 | 1.5 kg de tomates maduros | 1.5 | kilogram | tomates | maduros | No |
| 8 | 2 cucharadas de aceite de oliva | 2 | tablespoon | aceite de oliva | — | No |
| 9 | 1 cucharadita de pimentón dulce | 1 | teaspoon | pimentón dulce | — | No |
| 10 | 1/2 cucharadita de comino | 0.5 | teaspoon | comino | — | No |
| 11 | 1/4 l de nata para cocinar | 0.25 | litre | nata para cocinar | — | No |
| 12 | 2 huevos | 2 | — | huevos | — | No |
| 13 | 3 zanahorias | 3 | — | zanahorias | — | No |
| 14 | un pimiento rojo | 1 | — | pimiento rojo | — | No |
| 15 | dos calabacines | 2 | — | calabacines | — | No |
| 16 | media cebolla picada | 0.5 | — | cebolla | picada | No |
| 17 | 1 cebolla, cortada en juliana | 1 | — | cebolla | cortada en juliana | No |
| 18 | 100 g de queso rallado | 100 | gram | queso | rallado | No |
| 19 | 50 g de mantequilla derretida | 50 | gram | mantequilla | derretida | No |
| 20 | 2 dientes de ajo | 2 | clove | ajo | — | No |
| 21 | 1 lata de tomate triturado | 1 | can | tomate triturado | — | No |
| 22 | sal al gusto | — | — | sal | al gusto | No |
| 23 | pimienta negra | — | — | pimienta negra | — | No |
| 24 | perejil fresco para decorar | — | — | perejil fresco | para decorar | No |
| 25 | aceite de oliva | — | — | aceite de oliva | — | No |
| 26 | 2-3 dientes de ajo | — | clove | ajo | — | Yes: range |
| 27 | un puñado de nueces | — | — | nueces | — | Yes: vague amount |
| 28 | una pizca de nuez moscada | — | — | nuez moscada | — | Yes: vague amount |
| 29 | un chorrito de vino blanco | — | — | vino blanco | — | Yes: vague amount |
| 30 | 1 ramita de romero | 1 | — | romero | — | Yes: unknown unit |

## Assumptions to check

- Lines 20 and 21 treat "diente" and "lata" as units the application knows, and line 30
  treats "ramita" as unknown. Technical planning has to confirm the list of units; if it
  differs, the expected result of these lines changes.
- Words such as "maduros", "rallado" or "derretida" are expected as remarks, while "picada"
  in "carne picada" and "dulce" in "pimentón dulce" belong to the ingredient name.
- Lines 27 to 29 treat "puñado", "pizca" and "chorrito" as vague amounts, not as units.
