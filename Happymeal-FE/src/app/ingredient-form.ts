import { FormBuilder } from '@angular/forms';
import { Ingredient } from './recipes';
import { positiveNumber, recipeLimits, requiredText, textLimit } from './recipe-validation';

/** The fields and rules of one ingredient, shared by the editor rows and the recognized lines. */
export function createIngredientGroup(fb: FormBuilder, ingredient?: Partial<Ingredient>) {
  return fb.group({
    name: [ingredient?.name ?? '', [requiredText, textLimit(recipeLimits.ingredientName)]],
    quantity: [ingredient?.quantity ?? (null as number | null), positiveNumber],
    unit: [ingredient?.unit ?? ''],
    remark: [ingredient?.remark ?? '', textLimit(recipeLimits.ingredientRemark)],
  });
}
