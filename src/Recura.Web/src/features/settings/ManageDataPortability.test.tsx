import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { vi } from 'vitest';
import { clearTokens, setTokens } from '../../api/tokenStorage';
import i18n from '../../i18n';
import { ManageDataPortability } from './ManageDataPortability';

function renderComponent() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });

  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ManageDataPortability />
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

function createJsonFile(content: string, name = 'backup.json'): File {
  return new File([content], name, { type: 'application/json' });
}

describe('ManageDataPortability', () => {
  beforeEach(async () => {
    setTokens({ accessToken: 'test-access-token', refreshToken: 'test-refresh-token' });
    await i18n.changeLanguage('en');
  });

  afterEach(() => {
    vi.restoreAllMocks();
    clearTokens();
  });

  it('triggers authenticated downloads for JSON and CSV exports using Content-Disposition filename', async () => {
    const createObjectUrlSpy = vi.fn().mockReturnValue('blob:recura-download');
    const revokeObjectUrlSpy = vi.fn();
    Object.defineProperty(URL, 'createObjectURL', {
      configurable: true,
      writable: true,
      value: createObjectUrlSpy,
    });
    Object.defineProperty(URL, 'revokeObjectURL', {
      configurable: true,
      writable: true,
      value: revokeObjectUrlSpy,
    });

    const clickedDownloads: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      clickedDownloads.push(this.download);
    });

    const fetchMock = vi.fn().mockImplementation(async (input: string | URL) => {
      const url = String(input);
      if (url === '/api/v1/data/export/json') {
        return {
          ok: true,
          status: 200,
          headers: new Headers({
            'Content-Disposition': 'attachment; filename="recura-backup-2026-12-22.json"',
          }),
          blob: async () => new Blob(['{"version":1}'], { type: 'application/json' }),
        } as Response;
      }
      if (url === '/api/v1/data/export/csv?dataset=subscriptions') {
        return {
          ok: true,
          status: 200,
          headers: new Headers({
            'Content-Disposition': 'attachment; filename="recura-subscriptions-2026-12-22.csv"',
          }),
          blob: async () => new Blob(['Name\nSpotify'], { type: 'text/csv' }),
        } as Response;
      }
      if (url === '/api/v1/data/export/csv?dataset=payments') {
        return {
          ok: true,
          status: 200,
          headers: new Headers({
            'Content-Disposition': 'attachment; filename="recura-payments-2026-12-22.csv"',
          }),
          blob: async () => new Blob(['SubscriptionName\nSpotify'], { type: 'text/csv' }),
        } as Response;
      }
      return { ok: false, status: 404, json: async () => ({}) } as Response;
    });
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    fireEvent.click(screen.getByRole('button', { name: 'Export JSON backup' }));
    await waitFor(() => expect(clickedDownloads).toContain('recura-backup-2026-12-22.json'));

    fireEvent.click(screen.getByRole('button', { name: 'Export subscriptions (CSV)' }));
    await waitFor(() => expect(clickedDownloads).toContain('recura-subscriptions-2026-12-22.csv'));

    fireEvent.click(screen.getByRole('button', { name: 'Export payments (CSV)' }));
    await waitFor(() => expect(clickedDownloads).toContain('recura-payments-2026-12-22.csv'));

    for (const call of fetchMock.mock.calls) {
      const init = call[1] as RequestInit;
      const headers = new Headers(init.headers);
      expect(headers.get('Authorization')).toBe('Bearer test-access-token');
    }

    expect(createObjectUrlSpy).toHaveBeenCalledTimes(3);
    expect(revokeObjectUrlSpy).toHaveBeenCalledTimes(3);
    expect(revokeObjectUrlSpy).toHaveBeenCalledWith('blob:recura-download');
  });

  it('shows an error immediately when an invalid JSON file is selected', async () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    const fileInput = screen.getByLabelText('Backup JSON file');
    fireEvent.change(fileInput, { target: { files: [createJsonFile('{not valid json')] } });

    expect(
      await screen.findByText('The selected file is not valid Recura JSON backup data.'),
    ).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Import backup' }));
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('imports in Merge mode by default and displays summary counts', async () => {
    const backup = { version: 1, categories: [], paymentMethods: [], subscriptions: [] };
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({
        mode: 'Merge',
        categoriesImported: 2,
        paymentMethodsImported: 1,
        subscriptionsImported: 5,
        paymentRecordsImported: 12,
        paymentRecordsSkipped: 3,
      }),
    } as Response);
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    const fileInput = screen.getByLabelText('Backup JSON file');
    fireEvent.change(fileInput, {
      target: { files: [createJsonFile(JSON.stringify(backup))] },
    });

    expect(await screen.findByText('Ready to import: backup.json')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('button', { name: 'Import backup' }));

    expect(await screen.findByText('Import complete (Merge)')).toBeInTheDocument();
    expect(screen.getByText('2')).toBeInTheDocument();
    expect(screen.getByText('1')).toBeInTheDocument();
    expect(screen.getByText('5')).toBeInTheDocument();
    expect(screen.getByText('12 (3 skipped)')).toBeInTheDocument();

    expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/data/import',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ mode: 'Merge', data: backup }),
      }),
    );
  });

  it('requires fresh confirmation checkbox before enabling submit in Replace mode when file changes', async () => {
    const backup = { version: 1, subscriptions: [] };
    const fetchMock = vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      json: async () => ({
        mode: 'Replace',
        categoriesImported: 1,
        paymentMethodsImported: 0,
        subscriptionsImported: 1,
        paymentRecordsImported: 0,
        paymentRecordsSkipped: 0,
      }),
    } as Response);
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    const fileInput = screen.getByLabelText('Backup JSON file');
    fireEvent.change(fileInput, {
      target: { files: [createJsonFile(JSON.stringify(backup), 'first.json')] },
    });
    expect(await screen.findByText('Ready to import: first.json')).toBeInTheDocument();

    fireEvent.click(screen.getByRole('radio', { name: /Replace/ }));

    expect(screen.getByText(/removes all your current subscriptions/i)).toBeInTheDocument();

    const submitButton = screen.getByRole('button', { name: 'Import backup' });
    expect(submitButton).toBeDisabled();

    const firstCheckbox = screen.getByRole('checkbox', {
      name: 'I understand that my current data will be replaced by first.json.',
    });
    fireEvent.click(firstCheckbox);
    expect(submitButton).toBeEnabled();

    // P0 regression: selecting another backup file MUST reset Replace confirmation.
    fireEvent.change(fileInput, {
      target: { files: [createJsonFile(JSON.stringify(backup), 'second.json')] },
    });
    expect(await screen.findByText('Ready to import: second.json')).toBeInTheDocument();
    expect(submitButton).toBeDisabled();

    const secondCheckbox = screen.getByRole('checkbox', {
      name: 'I understand that my current data will be replaced by second.json.',
    });
    expect(secondCheckbox).not.toBeChecked();
    fireEvent.click(secondCheckbox);
    expect(submitButton).toBeEnabled();

    fireEvent.click(submitButton);

    expect(await screen.findByText('Import complete (Replace)')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      '/api/v1/data/import',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ mode: 'Replace', data: backup }),
      }),
    );
  });

  it('rejects files larger than 5 MB before reading them', async () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);

    renderComponent();

    const oversizedFile = new File(['{}'], 'huge.json', { type: 'application/json' });
    Object.defineProperty(oversizedFile, 'size', { value: 5 * 1024 * 1024 + 1 });
    const textSpy = vi.fn();
    Object.defineProperty(oversizedFile, 'text', { value: textSpy });
    const readAsTextSpy = vi.spyOn(FileReader.prototype, 'readAsText');

    const fileInput = screen.getByLabelText('Backup JSON file');
    fireEvent.change(fileInput, { target: { files: [oversizedFile] } });

    expect(await screen.findByText('Backup file exceeds the 5 MB limit.')).toBeInTheDocument();
    expect(textSpy).not.toHaveBeenCalled();
    expect(readAsTextSpy).not.toHaveBeenCalled();
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
