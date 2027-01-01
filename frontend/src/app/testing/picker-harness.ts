import { vi } from 'vitest';
import { PICKER_DEBOUNCE_MS } from '../shared/record-picker';
import { openForm } from './form-harness';

/** What a test does with a picker on a routed page. Needs fake timers. */
export function pickerControls(page: Awaited<ReturnType<typeof openForm>>) {
  return {
    search: async (term: string) => {
      const input = page.find('input[type="search"]') as HTMLInputElement;
      input.value = term;
      input.dispatchEvent(new Event('input'));
      await vi.advanceTimersByTimeAsync(PICKER_DEBOUNCE_MS);
      await page.settle();
    },
    pick: async (title: string) => {
      const label = [...page.element().querySelectorAll('label')].find(
        (l) => l.querySelector('strong')?.textContent === title,
      );
      label?.querySelector('input')?.click();
      await page.settle();
    },
    button: (name: string) =>
      [...page.element().querySelectorAll('button')].find(
        (b) => b.textContent.replace(/\s+/g, ' ').trim() === name,
      ),
    /**
     * Takes the request that is out, to look at it and then answer it: finding a request removes
     * it from the testing controller, so it cannot be looked for twice.
     */
    take: (method: string, path: string) => {
      const request = page.one(method, path);
      const { params } = request.request;
      return {
        params: Object.fromEntries(params.keys().map((key) => [key, params.get(key)])),
        body: request.request.body as unknown,
        answer: async (body: object, status = 200) => {
          request.flush(body, { status, statusText: 'x' });
          await page.settle();
        },
      };
    },
  };
}
