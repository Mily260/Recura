import { AlertTriangle, Download, Upload } from 'lucide-react';
import { useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  downloadJsonBackup,
  downloadPaymentsCsv,
  downloadSubscriptionsCsv,
  useImportDataMutation,
  type ImportDataResponse,
  type ImportMode,
} from '../../api/dataPortability';

type ExportKind = 'json' | 'subscriptionsCsv' | 'paymentsCsv';

const MAX_IMPORT_FILE_BYTES = 5 * 1024 * 1024;

interface ParsedBackupSummary {
  categories: number;
  methods: number;
  subscriptions: number;
  payments: number;
}

function resolveApiError(error: unknown, fallback: string): string {
  if (error instanceof ApiError) {
    if (error.errors) {
      const firstGroup = Object.values(error.errors)[0];
      if (firstGroup?.[0]) {
        return firstGroup[0];
      }
    }
    if (error.detail) {
      return error.detail;
    }
  }
  return fallback;
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function inspectBackup(parsed: Record<string, unknown>): ParsedBackupSummary | null {
  if (parsed.version !== 1) {
    return null;
  }
  const hasAnyArray =
    Array.isArray(parsed.categories) ||
    Array.isArray(parsed.paymentMethods) ||
    Array.isArray(parsed.subscriptions) ||
    Array.isArray(parsed.paymentRecords);
  if (!hasAnyArray) {
    return null;
  }
  return {
    categories: Array.isArray(parsed.categories) ? parsed.categories.length : 0,
    methods: Array.isArray(parsed.paymentMethods) ? parsed.paymentMethods.length : 0,
    subscriptions: Array.isArray(parsed.subscriptions) ? parsed.subscriptions.length : 0,
    payments: Array.isArray(parsed.paymentRecords) ? parsed.paymentRecords.length : 0,
  };
}

function readFileText(file: File): Promise<string> {
  if (typeof file.text === 'function') {
    return file.text();
  }

  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(typeof reader.result === 'string' ? reader.result : '');
    reader.onerror = () => reject(reader.error ?? new Error('Failed to read file.'));
    reader.readAsText(file);
  });
}

export function ManageDataPortability() {
  const { t } = useTranslation();
  const importMutation = useImportDataMutation();
  const fileInputRef = useRef<HTMLInputElement>(null);
  const readIdRef = useRef(0);

  const [activeExport, setActiveExport] = useState<ExportKind | null>(null);
  const [exportFeedback, setExportFeedback] = useState<{
    kind: 'ok' | 'error';
    message: string;
  } | null>(null);

  const [mode, setMode] = useState<ImportMode>('Merge');
  const [replaceConfirmed, setReplaceConfirmed] = useState(false);
  const [selectedFileName, setSelectedFileName] = useState<string | null>(null);
  const [parsedData, setParsedData] = useState<Record<string, unknown> | null>(null);
  const [backupSummary, setBackupSummary] = useState<ParsedBackupSummary | null>(null);
  const [isReadingFile, setIsReadingFile] = useState(false);
  const [importFileError, setImportFileError] = useState<string | null>(null);
  const [importApiError, setImportApiError] = useState<string | null>(null);
  const [importSummary, setImportSummary] = useState<ImportDataResponse | null>(null);

  const handleExport = async (kind: ExportKind, action: () => Promise<void>) => {
    setExportFeedback(null);
    setActiveExport(kind);
    try {
      await action();
      setExportFeedback({ kind: 'ok', message: t('dataPortability.exportSuccess') });
    } catch (error) {
      setExportFeedback({
        kind: 'error',
        message: resolveApiError(error, t('dataPortability.exportError')),
      });
    } finally {
      setActiveExport(null);
    }
  };

  const handleFileChange = async (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    readIdRef.current += 1;
    const currentReadId = readIdRef.current;

    // Always require fresh Replace confirmation for every newly chosen file.
    setReplaceConfirmed(false);
    setImportSummary(null);
    setImportApiError(null);
    setBackupSummary(null);

    if (!file) {
      setIsReadingFile(false);
      setSelectedFileName(null);
      setParsedData(null);
      setImportFileError(null);
      return;
    }

    setSelectedFileName(file.name);
    setParsedData(null);
    setImportFileError(null);

    if (file.size > MAX_IMPORT_FILE_BYTES) {
      setIsReadingFile(false);
      setImportFileError(t('dataPortability.fileTooLargeError'));
      return;
    }

    setIsReadingFile(true);

    try {
      const rawText = await readFileText(file);
      if (readIdRef.current !== currentReadId) {
        return;
      }

      const parsed: unknown = JSON.parse(rawText);
      if (!isPlainObject(parsed)) {
        setImportFileError(t('dataPortability.invalidJsonError'));
        return;
      }

      const summary = inspectBackup(parsed);
      if (!summary) {
        setImportFileError(t('dataPortability.invalidStructureError'));
        return;
      }

      setParsedData(parsed);
      setBackupSummary(summary);
    } catch {
      if (readIdRef.current !== currentReadId) {
        return;
      }
      setImportFileError(t('dataPortability.invalidJsonError'));
    } finally {
      if (readIdRef.current === currentReadId) {
        setIsReadingFile(false);
      }
    }
  };

  const handleModeChange = (nextMode: ImportMode) => {
    setMode(nextMode);
    setReplaceConfirmed(false);
    setImportApiError(null);
  };

  const handleImportSubmit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    setImportSummary(null);
    setImportApiError(null);

    if (isReadingFile) {
      return;
    }

    if (!parsedData) {
      if (!importFileError) {
        setImportFileError(t('dataPortability.fileRequiredError'));
      }
      fileInputRef.current?.focus();
      return;
    }

    if (mode === 'Replace' && !replaceConfirmed) {
      return;
    }

    importMutation.mutate(
      { mode, data: parsedData },
      {
        onSuccess: (summary) => {
          setImportSummary(summary);
          setParsedData(null);
          setBackupSummary(null);
          setSelectedFileName(null);
          setImportFileError(null);
          setReplaceConfirmed(false);
          if (fileInputRef.current) {
            fileInputRef.current.value = '';
          }
        },
        onError: (error) => {
          setReplaceConfirmed(false);
          setImportApiError(resolveApiError(error, t('dataPortability.importError')));
        },
      },
    );
  };

  const isSubmitDisabled =
    importMutation.isPending || isReadingFile || (mode === 'Replace' && !replaceConfirmed);
  const displayFileName = selectedFileName ?? 'backup.json';

  return (
    <section aria-labelledby="data-portability-title" className="space-y-10">
      <div className="border-b border-[var(--ui-border)] pb-4">
        <h2 id="data-portability-title" className="text-lg font-medium text-[var(--ui-text)]">
          {t('dataPortability.title')}
        </h2>
        <p className="mt-1 text-sm text-[var(--ui-text-muted)]">{t('dataPortability.subtitle')}</p>
      </div>

      <div className="space-y-4">
        <div>
          <h3 className="text-sm font-medium text-[var(--ui-text)]">
            {t('dataPortability.exportTitle')}
          </h3>
          <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
            {t('dataPortability.exportSubtitle')}
          </p>
        </div>

        <ul className="ui-ledger-list">
          <li className="flex flex-col gap-3 py-3.5 sm:flex-row sm:items-center sm:justify-between">
            <div className="min-w-0">
              <p className="text-sm font-medium text-[var(--ui-text)]">
                {t('dataPortability.exportJson')}
              </p>
              <p className="mt-0.5 text-xs text-[var(--ui-text-muted)]">
                {t('dataPortability.exportJsonHint')}
              </p>
            </div>
            <button
              type="button"
              disabled={activeExport !== null}
              onClick={() => void handleExport('json', downloadJsonBackup)}
              className="ui-btn-secondary shrink-0"
            >
              <Download className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
              {activeExport === 'json'
                ? t('dataPortability.exporting')
                : t('dataPortability.exportJson')}
            </button>
          </li>

          <li className="flex flex-col gap-3 py-3.5 sm:flex-row sm:items-center sm:justify-between">
            <div className="min-w-0">
              <p className="text-sm font-medium text-[var(--ui-text)]">
                {t('dataPortability.exportSubscriptionsCsv')}
              </p>
              <p className="mt-0.5 text-xs text-[var(--ui-text-muted)]">
                {t('dataPortability.exportSubscriptionsCsvHint')}
              </p>
            </div>
            <button
              type="button"
              disabled={activeExport !== null}
              onClick={() => void handleExport('subscriptionsCsv', downloadSubscriptionsCsv)}
              className="ui-btn-secondary shrink-0"
            >
              <Download className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
              {activeExport === 'subscriptionsCsv'
                ? t('dataPortability.exporting')
                : t('dataPortability.exportSubscriptionsCsv')}
            </button>
          </li>

          <li className="flex flex-col gap-3 py-3.5 sm:flex-row sm:items-center sm:justify-between">
            <div className="min-w-0">
              <p className="text-sm font-medium text-[var(--ui-text)]">
                {t('dataPortability.exportPaymentsCsv')}
              </p>
              <p className="mt-0.5 text-xs text-[var(--ui-text-muted)]">
                {t('dataPortability.exportPaymentsCsvHint')}
              </p>
            </div>
            <button
              type="button"
              disabled={activeExport !== null}
              onClick={() => void handleExport('paymentsCsv', downloadPaymentsCsv)}
              className="ui-btn-secondary shrink-0"
            >
              <Download className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
              {activeExport === 'paymentsCsv'
                ? t('dataPortability.exporting')
                : t('dataPortability.exportPaymentsCsv')}
            </button>
          </li>
        </ul>

        {exportFeedback ? (
          <p
            role={exportFeedback.kind === 'error' ? 'alert' : 'status'}
            className={
              exportFeedback.kind === 'error'
                ? 'ui-alert-error px-3.5 py-2.5 text-xs'
                : 'ui-alert-success px-3.5 py-2.5 text-xs'
            }
          >
            {exportFeedback.message}
          </p>
        ) : null}
      </div>

      <form
        onSubmit={handleImportSubmit}
        aria-labelledby="data-import-heading"
        className="space-y-5 border-t border-[var(--ui-border)] pt-8"
      >
        <div>
          <h3 id="data-import-heading" className="text-sm font-medium text-[var(--ui-text)]">
            {t('dataPortability.importTitle')}
          </h3>
          <p className="mt-1 text-xs text-[var(--ui-text-muted)]">
            {t('dataPortability.importSubtitle')}
          </p>
        </div>

        <div className="space-y-5">
          <div>
            <label
              htmlFor="import-backup-file"
              className="mb-1.5 block text-sm font-medium text-[var(--ui-text-secondary)]"
            >
              {t('dataPortability.fileLabel')}
            </label>
            <input
              ref={fileInputRef}
              id="import-backup-file"
              name="backupFile"
              type="file"
              accept="application/json,.json"
              aria-invalid={importFileError !== null ? 'true' : undefined}
              aria-describedby="import-backup-hint"
              onChange={(event) => void handleFileChange(event)}
              className="ui-input py-1.5 text-xs text-[var(--ui-text-secondary)] file:mr-3 file:rounded file:border file:border-[var(--ui-border-strong)] file:bg-[var(--ui-raised)] file:px-3 file:py-1.5 file:text-xs file:font-medium file:text-[var(--ui-text)] hover:file:bg-[var(--ui-active)]"
            />
            <p id="import-backup-hint" className="mt-1.5 text-xs text-[var(--ui-text-muted)]">
              {isReadingFile
                ? t('dataPortability.fileReading')
                : selectedFileName && !importFileError && parsedData
                  ? t('dataPortability.fileReady', { name: selectedFileName })
                  : t('dataPortability.fileHint')}
            </p>
            {backupSummary ? (
              <p className="mt-1 text-xs text-[var(--ui-text-secondary)] tabular-nums">
                {t('dataPortability.fileSummary', {
                  categories: backupSummary.categories,
                  methods: backupSummary.methods,
                  subscriptions: backupSummary.subscriptions,
                  payments: backupSummary.payments,
                })}
              </p>
            ) : null}
          </div>

          <fieldset className="space-y-2.5">
            <legend className="text-sm font-medium text-[var(--ui-text-secondary)]">
              {t('dataPortability.modeLegend')}
            </legend>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <label
                htmlFor="import-mode-merge"
                className={`branded-choice flex min-w-0 cursor-pointer items-start gap-2.5 rounded-lg border p-3.5 transition-colors ${
                  mode === 'Merge'
                    ? 'border-[var(--ui-accent)] bg-[var(--ui-accent-soft)]'
                    : 'border-[var(--ui-border)] bg-[var(--ui-surface)] hover:border-[var(--ui-border-strong)]'
                }`}
              >
                <input
                  id="import-mode-merge"
                  type="radio"
                  name="importMode"
                  value="Merge"
                  checked={mode === 'Merge'}
                  onChange={() => handleModeChange('Merge')}
                  className="mt-0.5 h-4 w-4 shrink-0"
                />
                <span className="min-w-0">
                  <span className="block text-sm font-medium text-[var(--ui-text)]">
                    {t('dataPortability.modeMergeLabel')}
                  </span>
                  <span className="mt-0.5 block text-xs text-[var(--ui-text-secondary)]">
                    {t('dataPortability.modeMergeDescription')}
                  </span>
                </span>
              </label>

              <label
                htmlFor="import-mode-replace"
                className={`branded-choice flex min-w-0 cursor-pointer items-start gap-2.5 rounded-lg border p-3.5 transition-colors ${
                  mode === 'Replace'
                    ? 'border-[var(--ui-danger)] bg-[var(--ui-danger-bg)]'
                    : 'border-[var(--ui-border)] bg-[var(--ui-surface)] hover:border-[var(--ui-border-strong)]'
                }`}
              >
                <input
                  id="import-mode-replace"
                  type="radio"
                  name="importMode"
                  value="Replace"
                  checked={mode === 'Replace'}
                  onChange={() => handleModeChange('Replace')}
                  className="mt-0.5 h-4 w-4 shrink-0"
                />
                <span className="min-w-0">
                  <span className="block text-sm font-medium text-[var(--ui-text)]">
                    {t('dataPortability.modeReplaceLabel')}
                  </span>
                  <span className="mt-0.5 block text-xs text-[var(--ui-text-secondary)]">
                    {t('dataPortability.modeReplaceDescription')}
                  </span>
                </span>
              </label>
            </div>
          </fieldset>

          {mode === 'Replace' ? (
            <div role="alert" className="ui-alert-error space-y-3 p-4 text-xs">
              <p className="flex items-start gap-2.5 font-medium">
                <AlertTriangle
                  aria-hidden="true"
                  className="mt-0.5 h-4 w-4 shrink-0"
                  strokeWidth={1.5}
                />
                <span>{t('dataPortability.replaceWarning', { name: displayFileName })}</span>
              </p>

              <button
                type="button"
                disabled={activeExport !== null}
                onClick={() => void handleExport('json', downloadJsonBackup)}
                className="ui-btn-secondary px-3 text-xs"
              >
                <Download className="h-3.5 w-3.5 shrink-0" strokeWidth={1.5} aria-hidden="true" />
                {t('dataPortability.exportFirstAction')}
              </button>

              <label
                htmlFor="import-replace-confirm"
                className="branded-choice flex cursor-pointer items-center gap-2.5 text-xs font-medium text-[var(--ui-text)]"
              >
                <input
                  id="import-replace-confirm"
                  name="confirmReplace"
                  type="checkbox"
                  checked={replaceConfirmed}
                  onChange={(event) => setReplaceConfirmed(event.target.checked)}
                  className="h-4 w-4 shrink-0"
                />
                <span>{t('dataPortability.replaceConfirmLabel', { name: displayFileName })}</span>
              </label>
            </div>
          ) : null}

          {importFileError ? (
            <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-xs">
              {importFileError}
            </p>
          ) : null}

          {importApiError ? (
            <p role="alert" className="ui-alert-error px-3.5 py-2.5 text-xs">
              {importApiError}
            </p>
          ) : null}

          {importSummary ? (
            <div role="status" className="ui-alert-success p-4 text-xs">
              <p className="font-medium">
                {t('dataPortability.importSuccessTitle', {
                  mode: t(`dataPortability.modeLabel.${importSummary.mode}`),
                })}
              </p>
              <dl className="mt-3 grid grid-cols-2 gap-x-4 gap-y-2 text-[var(--ui-text)] sm:grid-cols-4">
                <div>
                  <dt className="text-[var(--ui-text-secondary)]">
                    {t('dataPortability.summary.categories')}
                  </dt>
                  <dd className="mt-0.5 font-medium tabular-nums">
                    {importSummary.categoriesImported}
                  </dd>
                </div>
                <div>
                  <dt className="text-[var(--ui-text-secondary)]">
                    {t('dataPortability.summary.paymentMethods')}
                  </dt>
                  <dd className="mt-0.5 font-medium tabular-nums">
                    {importSummary.paymentMethodsImported}
                  </dd>
                </div>
                <div>
                  <dt className="text-[var(--ui-text-secondary)]">
                    {t('dataPortability.summary.subscriptions')}
                  </dt>
                  <dd className="mt-0.5 font-medium tabular-nums">
                    {importSummary.subscriptionsImported}
                  </dd>
                </div>
                <div>
                  <dt className="text-[var(--ui-text-secondary)]">
                    {t('dataPortability.summary.paymentRecords')}
                  </dt>
                  <dd className="mt-0.5 font-medium tabular-nums">
                    {importSummary.paymentRecordsImported}
                    {importSummary.paymentRecordsSkipped > 0
                      ? ` (${t('dataPortability.summary.skippedCount', {
                          count: importSummary.paymentRecordsSkipped,
                        })})`
                      : ''}
                  </dd>
                </div>
              </dl>
            </div>
          ) : null}

          <div className="flex justify-end">
            <button type="submit" disabled={isSubmitDisabled} className="ui-btn-primary">
              <Upload className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
              {importMutation.isPending
                ? t('dataPortability.importing')
                : t('dataPortability.importSubmit')}
            </button>
          </div>
        </div>
      </form>
    </section>
  );
}
