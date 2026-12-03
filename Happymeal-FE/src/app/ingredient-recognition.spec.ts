import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { BehaviorSubject } from 'rxjs';
import { RecipePage } from './recipe-page';
import { Recipe, RecognizedLine, Recipes } from './recipes';

const draft: Recipe = {
  id: 'one',
  name: 'Sopa',
  description: null,
  ingredients: [{ name: 'ajo', quantity: 1, unit: 'diente', remark: null }],
  steps: [],
  tags: [],
  servings: null,
  preparationMinutes: null,
  isPublished: false,
  isHidden: false,
  version: 1,
};

function line(values: Partial<RecognizedLine>): RecognizedLine {
  return {
    text: 'línea',
    quantity: null,
    unit: null,
    name: 'sal',
    remark: null,
    mark: null,
    ...values,
  };
}

const lines: RecognizedLine[] = [
  line({ text: '200 g de harina', quantity: 200, unit: 'g', name: 'harina' }),
  line({ text: '2-3 dientes de ajo', unit: 'diente', name: 'ajo', mark: 'range' }),
  line({ text: '???', name: null, mark: 'notUnderstood' }),
];

function deferred<T>() {
  let resolve!: (value: T) => void;
  let reject!: (error: unknown) => void;
  const promise = new Promise<T>((success, failure) => {
    resolve = success;
    reject = failure;
  });
  return { promise, resolve, reject };
}

async function setup(recipe: Recipe | null = draft) {
  const params = new BehaviorSubject(convertToParamMap(recipe ? { id: recipe.id } : {}));
  const api = {
    get: vi.fn().mockResolvedValue(recipe),
    save: vi.fn(),
    recognizeIngredients: vi.fn().mockResolvedValue({ lines }),
  };
  await TestBed.configureTestingModule({
    imports: [RecipePage],
    providers: [
      provideRouter([]),
      { provide: Recipes, useValue: api },
      { provide: ActivatedRoute, useValue: { paramMap: params } },
    ],
  }).compileComponents();
  const fixture = TestBed.createComponent(RecipePage);
  vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  await settle(fixture);
  const page = fixture.componentInstance;
  if (recipe) page.edit();
  await settle(fixture);
  return { fixture, page, api, params, ui: ui(fixture) };
}

async function settle(fixture: ComponentFixture<unknown>) {
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();
}

function ui(fixture: ComponentFixture<unknown>) {
  const root = fixture.nativeElement as HTMLElement;
  const find = <T extends HTMLElement = HTMLElement>(selector: string) =>
    root.querySelector<T>(selector);
  return {
    find,
    all: (selector: string) => [...root.querySelectorAll<HTMLElement>(selector)],
    async fill(selector: string, value: string) {
      const control = find<HTMLInputElement>(selector)!;
      control.value = value;
      control.dispatchEvent(
        new Event(control.tagName === 'SELECT' ? 'change' : 'input', { bubbles: true }),
      );
      await settle(fixture);
    },
    async click(selector: string) {
      find<HTMLButtonElement>(selector)!.click();
      await settle(fixture);
    },
    async recognize(text = 'texto') {
      await this.fill('#recognition-text', text);
      await this.click('.recognize');
    },
  };
}

describe('Free-text ingredient entry', () => {
  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('shows each line with its original text and why it is marked, adding nothing yet', async () => {
    const { page, api, ui } = await setup();
    await ui.recognize('200 g de harina\n2-3 dientes de ajo\n???');
    expect(api.recognizeIngredients).toHaveBeenCalledWith(
      '200 g de harina\n2-3 dientes de ajo\n???',
    );
    expect(ui.all('.original').map((e) => e.textContent!.trim())).toEqual(lines.map((l) => l.text));
    expect(ui.all('.recognized-line.marked')).toHaveLength(2);
    expect(ui.find('#recognized-mark-2')!.textContent).toContain('intervalo');
    expect(ui.find('#recognized-mark-3')!.textContent).toContain('No se ha entendido');
    expect(ui.find<HTMLInputElement>('#recognized-quantity-2')!.value).toBe('');
    expect(ui.find<HTMLInputElement>('#recognized-name-3')!.value).toBe('');
    expect(ui.find('.recognition-status')!.textContent).toContain('2 necesitan atención');
    expect(page.ingredients).toHaveLength(1);
    expect(api.save).not.toHaveBeenCalled();
  });

  it.each([
    ['range', 'intervalo', 'range of amounts'],
    ['vagueAmount', 'imprecisa', 'vague'],
    ['unknownUnit', 'Unidad desconocida', 'Unknown unit'],
    ['notUnderstood', 'No se ha entendido', 'not understood'],
    ['tooLong', 'demasiado larga', 'too long'],
  ])('explains the %s mark in both languages', async (mark, spanish, english) => {
    const { fixture, page, api, ui } = await setup();
    api.recognizeIngredients.mockResolvedValue({ lines: [line({ mark })] });
    await ui.recognize();
    expect(ui.find('.mark-reason')!.textContent).toContain(spanish);
    page.i18n.setLanguage('en');
    await settle(fixture);
    expect(ui.find('.mark-reason')!.textContent).toContain(english);
  });

  it('appends exactly the kept lines, with corrections, after the existing ingredients', async () => {
    const { page, api, ui } = await setup();
    api.recognizeIngredients.mockResolvedValue({
      lines: [...lines, line({ text: 'ajo', name: 'ajo' })],
    });
    await ui.recognize();
    await ui.fill('#recognized-quantity-1', '250');
    await ui.fill('#recognized-unit-1', 'kg');
    await ui.fill('#recognized-remark-1', ' integral ');
    await ui.fill('#recognized-name-2', 'ajo');
    await ui.click('[aria-label="Descartar línea 3"]');
    expect(page.ingredients).toHaveLength(1);
    await ui.click('.confirm');
    expect(page.ingredients.getRawValue()).toEqual([
      { name: 'ajo', quantity: 1, unit: 'diente', remark: '' },
      { name: 'harina', quantity: 250, unit: 'kg', remark: 'integral' },
      { name: 'ajo', quantity: null, unit: 'diente', remark: '' },
      { name: 'ajo', quantity: null, unit: '', remark: '' },
    ]);
    expect(ui.find('.recognized-line')).toBeNull();
    expect(ui.find<HTMLTextAreaElement>('#recognition-text')!.value).toBe('');
    expect(ui.find('.recognition-status')!.textContent).toContain('3 ingredientes añadidos');
    expect(api.save).not.toHaveBeenCalled();
    api.save.mockResolvedValue(draft);
    await page.save();
    expect(api.save.mock.calls[0][1].ingredients).toHaveLength(4);
  });

  it('works for a new recipe', async () => {
    const { page, ui } = await setup(null);
    await ui.recognize();
    await ui.click('[aria-label="Descartar línea 3"]');
    await ui.click('.confirm');
    expect(page.ingredients.getRawValue().map((i) => i.name)).toEqual(['harina', 'ajo']);
  });

  it('adds nothing until incomplete lines are completed or discarded', async () => {
    const { page, ui } = await setup();
    await ui.recognize();
    await ui.click('.confirm');
    expect(page.ingredients).toHaveLength(1);
    expect(ui.find('[role=alert]')!.textContent).toContain('estas líneas: 3.');
    expect(ui.find('#recognized-name-3')!.getAttribute('aria-invalid')).toBe('true');
    expect(ui.find('#recognized-name-error-3')!.textContent).toContain('Completa');
    expect(ui.find('.original')).not.toBeNull();
    await ui.fill('#recognized-name-3', 'perejil');
    expect(ui.find('[role=alert]')).toBeNull();
    await ui.click('.confirm');
    expect(page.ingredients).toHaveLength(4);
  });

  it('does not turn a quantity the browser cannot parse into no quantity', async () => {
    const { page, ui } = await setup();
    await ui.recognize();
    await ui.click('[aria-label="Descartar línea 3"]');
    // jsdom does not report bad input: a browser gives an empty value and this validity flag.
    const input = ui.find<HTMLInputElement>('#recognized-quantity-2')!;
    let badInput = true;
    Object.defineProperty(input, 'validity', { get: () => ({ badInput }) });
    await ui.click('.confirm');
    expect(page.ingredients).toHaveLength(1);
    expect(input.getAttribute('aria-invalid')).toBe('true');
    expect(ui.find('#recognized-quantity-error-2')!.textContent).toContain(
      'Revisa «Cantidad del ingrediente 2»',
    );
    expect(ui.find('[role=alert]')!.textContent).toContain('estas líneas: 2.');
    await ui.click('.confirm');
    expect(page.ingredients).toHaveLength(1);
    badInput = false;
    await ui.fill('#recognized-quantity-2', '3');
    expect(ui.find('#recognized-quantity-error-2')!.textContent!.trim()).toBe('');
    await ui.click('.confirm');
    expect(page.ingredients.getRawValue()[2].quantity).toBe(3);
  });

  it('counts only the lines still under review in the status message', async () => {
    const { fixture, page, ui } = await setup();
    const status = () => ui.find('.recognition-status')!.textContent!.trim();
    await ui.recognize();
    expect(status()).toBe('3 líneas para revisar. 2 necesitan atención.');
    await ui.click('[aria-label="Descartar línea 3"]');
    expect(status()).toBe('2 líneas para revisar. 1 necesita atención.');
    await ui.click('[aria-label="Descartar línea 2"]');
    expect(status()).toBe('1 línea para revisar.');
    page.i18n.setLanguage('en');
    await settle(fixture);
    expect(status()).toBe('1 line to review.');
  });

  it('does not let Enter in a review field submit the recipe', async () => {
    const { ui } = await setup();
    await ui.recognize();
    const enter = new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true });
    ui.find('#recognized-name-1')!.dispatchEvent(enter);
    expect(enter.defaultPrevented).toBe(true);
  });

  it('adds nothing when the review is cancelled and keeps the typed text', async () => {
    const { page, ui } = await setup();
    await ui.recognize('mi texto');
    await ui.click('.recognition .cancel');
    expect(page.ingredients).toHaveLength(1);
    expect(ui.find('.recognized-line')).toBeNull();
    expect(ui.find<HTMLTextAreaElement>('#recognition-text')!.value).toBe('mi texto');
  });

  it('adds nothing when the editor is left without confirming', async () => {
    const { fixture, page, api, ui } = await setup();
    await ui.recognize();
    page.cancelEdit();
    await settle(fixture);
    page.edit();
    await settle(fixture);
    expect(page.ingredients).toHaveLength(1);
    expect(ui.find('.recognized-line')).toBeNull();
    expect(api.save).not.toHaveBeenCalled();
  });

  it('warns and adds nothing while the kept lines would exceed 100 ingredients', async () => {
    const { fixture, page, ui } = await setup({
      ...draft,
      ingredients: Array.from({ length: 98 }, () => draft.ingredients[0]),
    });
    await ui.recognize();
    expect(ui.find('#recognition-limit')!.textContent).toContain('sobran 1');
    expect(ui.find<HTMLButtonElement>('.confirm')!.disabled).toBe(true);
    page.addRecognized(draft.ingredients.concat(draft.ingredients, draft.ingredients));
    expect(page.ingredients).toHaveLength(98);
    await ui.click('[aria-label="Descartar línea 3"]');
    expect(ui.find('#recognition-limit')).toBeNull();
    await ui.click('.confirm');
    await settle(fixture);
    expect(page.ingredients).toHaveLength(100);
  });

  it.each([
    [
      new HttpErrorResponse({ status: 503, error: { code: 'recognition.unavailable' } }),
      'No se ha podido reconocer',
    ],
    [new HttpErrorResponse({ status: 0 }), 'No se puede conectar'],
    [
      new HttpErrorResponse({
        status: 400,
        error: {
          code: 'validation.failed',
          validationErrors: { text: [{ code: 'validation.maxItems', parameters: { max: 100 } }] },
        },
      }),
      '«Texto de ingredientes» admite hasta 100 elementos',
    ],
  ])('keeps the text after a failure and allows retrying', async (failure, message) => {
    const { page, api, ui } = await setup();
    api.recognizeIngredients.mockRejectedValueOnce(failure);
    await ui.recognize('200 g de harina');
    expect(ui.find('[role=alert]')!.textContent).toContain(message);
    expect(ui.find<HTMLTextAreaElement>('#recognition-text')!.value).toBe('200 g de harina');
    page.addIngredient();
    expect(page.ingredients).toHaveLength(2);
    await ui.click('.recognize');
    expect(ui.find('[role=alert]')).toBeNull();
    expect(ui.all('.recognized-line')).toHaveLength(3);
  });

  it('translates the unavailable error when the language changes', async () => {
    const { fixture, page, api, ui } = await setup();
    api.recognizeIngredients.mockRejectedValue(
      new HttpErrorResponse({ status: 503, error: { code: 'recognition.unavailable' } }),
    );
    await ui.recognize();
    page.i18n.setLanguage('en');
    await settle(fixture);
    expect(ui.find('[role=alert]')!.textContent).toContain('could not be recognized');
  });

  it('sends one request at a time', async () => {
    const { fixture, api, ui } = await setup();
    const response = deferred<{ lines: RecognizedLine[] }>();
    api.recognizeIngredients.mockReturnValue(response.promise);
    await ui.fill('#recognition-text', 'sal');
    const button = ui.find<HTMLButtonElement>('.recognize')!;
    button.click();
    button.click();
    fixture.detectChanges();
    expect(button.disabled).toBe(true);
    expect(api.recognizeIngredients).toHaveBeenCalledTimes(1);
    response.resolve({ lines });
    await settle(fixture);
  });

  it.each(['cancel', 'edit'])('ignores a stale response after %s', async (action) => {
    const { fixture, api, ui } = await setup();
    const old = deferred<{ lines: RecognizedLine[] }>();
    const current = deferred<{ lines: RecognizedLine[] }>();
    api.recognizeIngredients.mockReturnValueOnce(old.promise).mockReturnValueOnce(current.promise);
    const type = (value: string) => {
      const box = ui.find<HTMLTextAreaElement>('#recognition-text')!;
      box.value = value;
      box.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    const press = (selector: string) => {
      ui.find<HTMLButtonElement>(selector)!.click();
      fixture.detectChanges();
    };
    type('a');
    press('.recognize');
    if (action === 'cancel') press('.recognition .cancel');
    else type('b');
    press('.recognize');
    old.resolve({ lines: [line({ text: 'vieja' })] });
    await old.promise;
    fixture.detectChanges();
    expect(ui.find('.recognized-line')).toBeNull();
    expect(ui.find<HTMLButtonElement>('.recognize')!.disabled).toBe(true);
    current.resolve({ lines: [line({ text: 'nueva' })] });
    await settle(fixture);
    expect(api.recognizeIngredients).toHaveBeenCalledTimes(2);
    expect(ui.all('.original').map((e) => e.textContent!.trim())).toEqual(['nueva']);
  });

  it('does not carry a pending response over to another recipe', async () => {
    const { fixture, page, api, params, ui } = await setup();
    const response = deferred<{ lines: RecognizedLine[] }>();
    api.recognizeIngredients.mockReturnValue(response.promise);
    await ui.fill('#recognition-text', 'sal');
    ui.find<HTMLButtonElement>('.recognize')!.click();
    api.get.mockResolvedValue({ ...draft, id: 'two' });
    params.next(convertToParamMap({ id: 'two' }));
    fixture.detectChanges();
    response.resolve({ lines });
    await settle(fixture);
    page.edit();
    await settle(fixture);
    expect(ui.find('.recognized-line')).toBeNull();
    expect(ui.find<HTMLTextAreaElement>('#recognition-text')!.value).toBe('');
  });
});

describe('Recognition request', () => {
  it('posts the text as typed to the contract route', async () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    const response = TestBed.inject(Recipes).recognizeIngredients(' sal\n');
    const request = TestBed.inject(HttpTestingController).expectOne(
      '/api/recipes/ingredients/recognition',
    );
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ text: ' sal\n' });
    request.flush({ lines: [] });
    expect(await response).toEqual({ lines: [] });
  });
});
