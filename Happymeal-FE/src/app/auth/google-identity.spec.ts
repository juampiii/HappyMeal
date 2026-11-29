import { TestBed } from '@angular/core/testing';
import { GOOGLE_CLIENT_ID } from './auth-config';
import { GoogleIdentity, googleScriptUrl } from './google-identity';

const fakeId = () => ({
  initialize: vi.fn(),
  renderButton: vi.fn(),
  prompt: vi.fn(),
  disableAutoSelect: vi.fn(),
});

describe('GoogleIdentity', () => {
  afterEach(() => {
    delete (window as { google?: unknown }).google;
    document.querySelectorAll(`script[src="${googleScriptUrl}"]`).forEach((s) => s.remove());
  });

  it('uses an already loaded script and passes the configured client id', async () => {
    const id = fakeId();
    (window as { google?: unknown }).google = { accounts: { id } };
    TestBed.configureTestingModule({
      providers: [{ provide: GOOGLE_CLIENT_ID, useValue: 'test-client' }],
    });
    const onCredential = vi.fn();
    await TestBed.inject(GoogleIdentity).initialize(onCredential);
    const config = id.initialize.mock.calls[0][0];
    expect(config.client_id).toBe('test-client');
    config.callback({ credential: 'id-token' });
    expect(onCredential).toHaveBeenCalledWith('id-token');
  });

  it('loads the script by tag once and retries after a failure', async () => {
    const service = TestBed.inject(GoogleIdentity);
    const first = service.load();
    const second = service.load();
    const scripts = document.querySelectorAll(`script[src="${googleScriptUrl}"]`);
    expect(scripts.length).toBe(1);
    (scripts[0] as HTMLScriptElement).onerror?.(new Event('error'));
    await expect(first).rejects.toBeDefined();
    await expect(second).rejects.toBeDefined();

    const retry = service.load();
    const id = fakeId();
    (window as { google?: unknown }).google = { accounts: { id } };
    const script = document.querySelector<HTMLScriptElement>(`script[src="${googleScriptUrl}"]`);
    script!.onload?.(new Event('load'));
    await expect(retry).resolves.toBe(id);
  });
});
