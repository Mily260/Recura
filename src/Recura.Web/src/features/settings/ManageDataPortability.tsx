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

    setImportSummary(null);
    setImportApiError(null);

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

      setParsedData(parsed);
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
    if (nextMode !== 'Replace') {
      setReplaceConfirmed(false);
    }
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
          setSelectedFileName(null);
          setImportFileError(null);
          setReplaceConfirmed(false);
          if (fileInputRef.current) {
            fileInputRef.current.value = '';
          }
        },
        onError: (error) => {
          setImportApiError(resolveApiError(error, t('dataPortability.importError')));
        },
      },
    );
  };

  const isSubmitDisabled =
    importMutation.isPending || isReadingFile || (mode === 'Replace' && !replaceConfirmed);

  return (
    <section
      aria-labelledby="data-portability-title"
      className="rounded-2xl border border-recura-surface-elevated bg-recura-surface p-5 shadow-xl sm:p-6"
    >
      <h2 id="data-portability-title" className="text-lg font-semibold text-recura-white">
        {t('dataPortability.title')}
      </h2>
      <p className="mt-1 text-sm text-recura-slate-muted">{t('dataPortability.subtitle')}</p>

      <div className="mt-6 space-y-6">
        {/* Export */}
        <div className="rounded-xl border border-recura-surface-elevated bg-recura-navy/60 p-4">
          <h3 className="text-sm font-semibold text-recura-white">
            {t('dataPortability.exportTitle')}
          </h3>
          <p className="mt-0.5 text-xs text-recura-slate-muted">
            {t('dataPortability.exportSubtitle')}
          </p>

          <div className="mt-3 flex flex-wrap gap-2">
            <button
              type="button"
              disabled={activeExport !== null}
              onClick={() => void handleExport('json', downloadJsonBackup)}
              className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-3.5 py-2 text-xs font-semibold text-recura-white transition-colors hover:border-recura-cyan disabled:opacity-60"
            >
              {activeExport === 'json'
                ? t('dataPortability.exporting')
                : t('dataPortability.exportJson')}
            </button>
            <button
              type="button"
              disabled={activeExport !== null}
              onClick={() => void handleExport('subscriptionsCsv', downloadSubscriptionsCsv)}
              className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-3.5 py-2 text-xs font-semibold text-recura-white transition-colors hover:border-recura-cyan disabled:opacity-60"
            >
              {activeExport === 'subscriptionsCsv'
                ? t('dataPortability.exporting')
                : t('dataPortability.exportSubscriptionsCsv')}
            </button>
            <button
              type="button"
              disabled={activeExport !== null}
              onClick={() => void handleExport('paymentsCsv', downloadPaymentsCsv)}
              className="rounded-lg border border-recura-surface-elevated bg-recura-surface px-3.5 py-2 text-xs font-semibold text-recura-white transition-colors hover:border-recura-cyan disabled:opacity-60"
            >
              {activeExport === 'paymentsCsv'
                ? t('dataPortability.exporting')
                : t('dataPortability.exportPaymentsCsv')}
            </button>
          </div>

          {exportFeedback ? (
            <p
              role={exportFeedback.kind === 'error' ? 'alert' : 'status'}
              className={`mt-3 rounded-lg border px-3 py-2 text-xs ${
                exportFeedback.kind === 'error'
                  ? 'border-rose-500/40 bg-rose-950/40 text-rose-200'
                  : 'border-recura-mint/30 bg-emerald-950/30 text-recura-mint'
              }`}
            >
              {exportFeedback.message}
            </p>
          ) : null}
        </div>

        {/* Import */}
        <form
          onSubmit={handleImportSubmit}
          aria-labelledby="data-import-heading"
          className="rounded-xl border border-recura-surface-elevated bg-recura-navy/60 p-4"
        >
          <h3 id="data-import-heading" className="text-sm font-semibold text-recura-white">
            {t('dataPortability.importTitle')}
          </h3>
          <p className="mt-0.5 text-xs text-recura-slate-muted">
            {t('dataPortability.importSubtitle')}
          </p>

          <div className="mt-4 space-y-4">
            <div>
              <label
                htmlFor="import-backup-file"
                className="mb-1.5 block text-sm font-medium text-recura-white"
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
                className="block w-full rounded-lg border border-recura-surface-elevated bg-recura-navy px-3 py-2 text-xs text-recura-slate-muted file:mr-3 file:rounded-md file:border-0 file:bg-recura-surface-elevated file:px-3 file:py-1.5 file:text-xs file:font-semibold file:text-recura-white hover:file:text-recura-cyan focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-recura-cyan"
              />
              <p id="import-backup-hint" className="mt-1 text-xs text-recura-slate-muted">
                {selectedFileName && !importFileError && parsedData
                  ? t('dataPortability.fileReady', { name: selectedFileName })
                  : t('dataPortability.fileHint')}
              </p>
            </div>

            <fieldset className="space-y-2">
              <legend className="text-sm font-medium text-recura-white">
                {t('dataPortability.modeLegend')}
              </legend>

              <div className="grid gap-2 sm:grid-cols-2">
                <label
                  htmlFor="import-mode-merge"
                  className={`branded-choice flex cursor-pointer items-start gap-2.5 rounded-lg border p-3 transition-colors ${
                    mode === 'Merge'
                      ? 'border-recura-cyan/60 bg-sky-950/20'
                      : 'border-recura-surface-elevated bg-recura-navy hover:border-recura-slate'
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
                    <span className="block text-sm font-semibold text-recura-white">
                      {t('dataPortability.modeMergeLabel')}
                    </span>
                    <span className="mt-0.5 block text-xs text-recura-slate-muted">
                      {t('dataPortability.modeMergeDescription')}
                    </span>
                  </span>
                </label>

                <label
                  htmlFor="import-mode-replace"
                  className={`branded-choice flex cursor-pointer items-start gap-2.5 rounded-lg border p-3 transition-colors ${
                    mode === 'Replace'
                      ? 'border-rose-500/60 bg-rose-950/25'
                      : 'border-recura-surface-elevated bg-recura-navy hover:border-recura-slate'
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
                    <span className="block text-sm font-semibold text-recura-white">
                      {t('dataPortability.modeReplaceLabel')}
                    </span>
                    <span className="mt-0.5 block text-xs text-recura-slate-muted">
                      {t('dataPortability.modeReplaceDescription')}
                    </span>
                  </span>
                </label>
              </div>
            </fieldset>

            {mode === 'Replace' ? (
              <div
                role="alert"
                className="space-y-3 rounded-lg border border-rose-500/40 bg-rose-950/35 p-3 text-xs text-rose-200"
              >
                <p className="flex items-start gap-2 font-medium">
                  <svg
                    aria-hidden="true"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth="2"
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    className="mt-0.5 h-4 w-4 shrink-0 text-rose-300"
                  >
                    <path d="M10.29 3.86 1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0Z" />
                    <line x1="12" y1="9" x2="12" y2="13" />
                    <line x1="12" y1="17" x2="12.01" y2="17" />
                  </svg>
                  <span>{t('dataPortability.replaceWarning')}</span>
                </p>

                <label
                  htmlFor="import-replace-confirm"
                  className="branded-choice flex cursor-pointer items-center gap-2 text-xs font-medium text-recura-white"
                >
                  <input
                    id="import-replace-confirm"
                    name="confirmReplace"
                    type="checkbox"
                    checked={replaceConfirmed}
                    onChange={(event) => setReplaceConfirmed(event.target.checked)}
                    className="h-4 w-4 shrink-0"
                  />
                  <span>{t('dataPortability.replaceConfirmLabel')}</span>
                </label>
              </div>
            ) : null}

            {importFileError ? (
              <p
                role="alert"
                className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-xs text-rose-200"
              >
                {importFileError}
              </p>
            ) : null}

            {importApiError ? (
              <p
                role="alert"
                className="rounded-lg border border-rose-500/40 bg-rose-950/40 px-3 py-2 text-xs text-rose-200"
              >
                {importApiError}
              </p>
            ) : null}

            {importSummary ? (
              <div
                role="status"
                className="rounded-lg border border-recura-mint/30 bg-emerald-950/30 p-3 text-xs text-recura-mint"
              >
                <p className="font-semibold">
                  {t('dataPortability.importSuccessTitle', {
                    mode: t(`dataPortability.modeLabel.${importSummary.mode}`),
                  })}
                </p>
                <dl className="mt-2 grid grid-cols-2 gap-x-4 gap-y-1.5 text-recura-white sm:grid-cols-4">
                  <div>
                    <dt className="text-recura-slate-muted">
                      {t('dataPortability.summary.categories')}
                    </dt>
                    <dd className="font-semibold tabular-nums">
                      {importSummary.categoriesImported}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-recura-slate-muted">
                      {t('dataPortability.summary.paymentMethods')}
                    </dt>
                    <dd className="font-semibold tabular-nums">
                      {importSummary.paymentMethodsImported}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-recura-slate-muted">
                      {t('dataPortability.summary.subscriptions')}
                    </dt>
                    <dd className="font-semibold tabular-nums">
                      {importSummary.subscriptionsImported}
                    </dd>
                  </div>
                  <div>
                    <dt className="text-recura-slate-muted">
                      {t('dataPortability.summary.paymentRecords')}
                    </dt>
                    <dd className="font-semibold tabular-nums">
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
              <button
                type="submit"
                disabled={isSubmitDisabled}
                className="rounded-lg px-4 py-2 text-xs font-semibold text-recura-navy transition-opacity hover:opacity-95 disabled:cursor-not-allowed disabled:opacity-50"
                style={{ background: 'var(--recura-gradient)' }}
              >
                {importMutation.isPending
                  ? t('dataPortability.importing')
                  : t('dataPortability.importSubmit')}
              </button>
            </div>
          </div>
        </form>
      </div>
    </section>
  );
}
