import { HttpErrorResponse } from '@angular/common/http';
import {
  afterNextRender,
  Component,
  computed,
  DestroyRef,
  ElementRef,
  inject,
  Injector,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, FormControl, ReactiveFormsModule } from '@angular/forms';
import { ApiErrors } from './api-errors';
import { FieldError } from './field-error';
import { I18n } from './i18n/i18n';
import { TranslationKey } from './i18n/messages';
import { createIngredientGroup } from './ingredient-form';
import { recipeLimits } from './recipe-validation';
import { Ingredient, RecognizedLine, Recipes, units } from './recipes';

interface ReviewLine {
  /** Position in the recognized text, kept when other lines are discarded. */
  number: number;
  text: string;
  mark: string | null;
  form: ReturnType<typeof createIngredientGroup>;
}

type Status = { kind: 'pending' } | { kind: 'recognized' } | { kind: 'added'; count: number };

const markKeys: Record<string, TranslationKey> = {
  range: 'recognition.mark.range',
  vagueAmount: 'recognition.mark.vagueAmount',
  unknownUnit: 'recognition.mark.unknownUnit',
  notUnderstood: 'recognition.mark.notUnderstood',
  tooLong: 'recognition.mark.tooLong',
};

/**
 * Free-text ingredient entry: the member types lines, reviews how they were understood and
 * confirms. Nothing leaves this component until then.
 */
@Component({
  selector: 'app-ingredient-recognition',
  imports: [ReactiveFormsModule, FieldError],
  templateUrl: './ingredient-recognition.html',
})
export class IngredientRecognition {
  /** Ingredients the recipe form already holds. */
  readonly existing = input.required<number>();
  readonly confirmed = output<Ingredient[]>();

  readonly i18n = inject(I18n);
  private api = inject(Recipes);
  private apiErrors = inject(ApiErrors);
  private fb = inject(FormBuilder);
  private injector = inject(Injector);
  private host = inject<ElementRef<HTMLElement>>(ElementRef);

  private title = viewChild<ElementRef<HTMLElement>>('title');
  private textBox = viewChild<ElementRef<HTMLTextAreaElement>>('textBox');
  private recognizeButton = viewChild<ElementRef<HTMLButtonElement>>('recognizeButton');
  private reviewTitle = viewChild<ElementRef<HTMLElement>>('reviewTitle');

  readonly units = units;
  readonly limits = recipeLimits;
  readonly text = new FormControl('', { nonNullable: true });
  /** Null while there is nothing to review. */
  readonly lines = signal<ReviewLine[] | null>(null);
  readonly pending = signal(false);
  private failure = signal<unknown>(null);
  private statusState = signal<Status | null>(null);
  private confirmRejected = signal(false);
  /** Responses of any request other than the latest one are ignored. */
  private generation = 0;

  readonly serverError = this.failure.asReadonly();
  readonly textInvalid = computed(
    () => this.apiErrors.fieldMessages(this.failure(), 'text').length > 0,
  );
  readonly error = computed(() => {
    const error = this.failure();
    if (error === null) return '';
    return error instanceof HttpErrorResponse && (error.status === 0 || error.status === 400)
      ? this.apiErrors.message(error)
      : this.i18n.t('recognition.unavailable');
  });
  readonly status = computed(() => {
    const status = this.statusState();
    switch (status?.kind) {
      case 'pending':
        return this.i18n.t('recognition.pending');
      case 'recognized': {
        const lines = this.lines() ?? [];
        const marked = lines.filter((line) => line.mark).length;
        return [
          this.i18n.count('recognition.found.one', 'recognition.found.other', lines.length),
          marked
            ? this.i18n.count('recognition.marked.one', 'recognition.marked.other', marked)
            : '',
        ]
          .filter(Boolean)
          .join(' ');
      }
      case 'added':
        return this.i18n.count('recognition.added.one', 'recognition.added.other', status.count);
      default:
        return '';
    }
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.generation++);
    // Editing the text abandons the request in progress, which no longer matches it.
    this.text.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.abandonRequest();
      this.failure.set(null);
      this.statusState.set(null);
    });
  }

  async recognize() {
    const text = this.text.value;
    if (this.pending() || this.lines() || !text.trim()) return;
    const generation = ++this.generation;
    this.pending.set(true);
    this.failure.set(null);
    this.statusState.set({ kind: 'pending' });
    try {
      const response = await this.api.recognizeIngredients(text);
      if (generation !== this.generation) return;
      if (!Array.isArray(response?.lines) || !response.lines.length) {
        throw new Error('Invalid recognition response');
      }
      const lines = response.lines.map((line, index) => this.reviewLine(line, index + 1));
      this.confirmRejected.set(false);
      this.lines.set(lines);
      this.statusState.set({ kind: 'recognized' });
      this.focusLater(() => this.reviewTitle());
    } catch (error) {
      if (generation !== this.generation) return;
      this.failure.set(error);
      this.statusState.set(null);
      this.focusLater(() => this.recognizeButton());
    } finally {
      if (generation === this.generation) this.pending.set(false);
    }
  }

  cancel() {
    this.abandonRequest();
    this.lines.set(null);
    this.failure.set(null);
    this.statusState.set(null);
    this.focusLater(() => this.textBox());
  }

  discard(line: ReviewLine) {
    this.lines.update((lines) => lines?.filter((other) => other !== line) ?? null);
    this.focusLater(() => this.reviewTitle());
  }

  /** How many kept lines do not fit in the recipe. */
  excess(): number {
    return Math.max(0, this.existing() + (this.lines()?.length ?? 0) - recipeLimits.ingredients);
  }

  room(): number {
    return Math.max(0, recipeLimits.ingredients - this.existing());
  }

  /** Numbers of the lines that stopped the confirmation and still need attention. */
  rejectedLines(): string {
    if (!this.confirmRejected()) return '';
    return (this.lines() ?? [])
      .filter((line) => line.form.invalid)
      .map((line) => this.i18n.number(line.number))
      .join(', ');
  }

  confirm() {
    const lines = this.lines();
    if (!lines?.length || this.excess()) return;
    lines.forEach((line) => {
      this.rejectUnreadableQuantity(line);
      line.form.markAllAsTouched();
    });
    const invalid = lines.find((line) => line.form.invalid);
    this.confirmRejected.set(!!invalid);
    if (invalid) {
      this.focusLater(() => {
        const field = this.host.nativeElement.querySelector<HTMLElement>(
          `[data-line="${invalid.number}"] [aria-invalid="true"]`,
        );
        return field ? new ElementRef(field) : undefined;
      });
      return;
    }
    const ingredients = lines.map((line) => {
      const value = line.form.getRawValue();
      return {
        name: value.name!,
        quantity: value.quantity,
        unit: value.unit || null,
        remark: value.remark?.trim() || null,
      };
    });
    this.lines.set(null);
    this.text.setValue('');
    this.statusState.set({ kind: 'added', count: ingredients.length });
    this.confirmed.emit(ingredients);
    this.focusLater(() => this.title());
  }

  markReason(mark: string): string {
    return this.i18n.t(markKeys[mark] ?? 'recognition.mark.other');
  }

  fieldInvalid(control: AbstractControl): boolean {
    return control.invalid && (control.touched || control.dirty);
  }

  fieldPath(line: ReviewLine, field: string): string {
    return `ingredients[${line.number - 1}].${field}`;
  }

  /** Enter in a review field must not submit, and so save, the surrounding recipe form. */
  keepRecipeUnsaved(event: Event) {
    if (event.target instanceof HTMLInputElement || event.target instanceof HTMLSelectElement) {
      event.preventDefault();
    }
  }

  private reviewLine(line: RecognizedLine, number: number): ReviewLine {
    return {
      number,
      text: line.text,
      mark: line.mark,
      form: createIngredientGroup(this.fb, {
        name: line.name ?? '',
        quantity: line.quantity,
        unit: units.some((unit) => unit.code === line.unit) ? line.unit : '',
        remark: line.remark,
      }),
    };
  }

  /**
   * Text a number input cannot parse (such as "2-3") reaches the form as no quantity, so only
   * the input itself can tell it apart from an empty one. Editing the field clears the error.
   */
  private rejectUnreadableQuantity(line: ReviewLine) {
    const input = this.host.nativeElement.querySelector<HTMLInputElement>(
      `#recognized-quantity-${line.number}`,
    );
    if (input?.validity.badInput) line.form.controls.quantity.setErrors({ badInput: true });
  }

  private abandonRequest() {
    this.generation++;
    this.pending.set(false);
  }

  /** Moves focus after rendering, unless the member has meanwhile moved to another control. */
  private focusLater(target: () => ElementRef<HTMLElement> | undefined) {
    afterNextRender(
      () => {
        const active = document.activeElement;
        if (!active || active === document.body || this.host.nativeElement.contains(active)) {
          target()?.nativeElement.focus();
        }
      },
      { injector: this.injector },
    );
  }
}
