import { Component, type ReactNode } from 'react';
import i18n from '../i18n';

interface ErrorBoundaryProps {
  children: ReactNode;
}

interface ErrorBoundaryState {
  hasError: boolean;
}

export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  state: ErrorBoundaryState = { hasError: false };

  static getDerivedStateFromError(): ErrorBoundaryState {
    return { hasError: true };
  }

  private handleReload = () => {
    window.location.reload();
  };

  private handleGoHome = () => {
    window.history.pushState(null, '', '/');
    this.setState({ hasError: false });
  };

  render() {
    if (this.state.hasError) {
      return (
        <main className="flex min-h-svh items-center justify-center bg-[var(--ui-bg)] px-6 py-12 text-[var(--ui-text)]">
          <div className="w-full max-w-md space-y-5 border-t border-[var(--ui-border-strong)] pt-6">
            <h1 className="font-display text-2xl font-medium tracking-[-0.015em] text-[var(--ui-text)]">
              {i18n.t('errors.boundaryTitle')}
            </h1>
            <p className="text-sm leading-relaxed text-[var(--ui-text-secondary)]">
              {i18n.t('errors.boundaryDescription')}
            </p>
            <div className="flex flex-wrap gap-3 pt-1">
              <button type="button" onClick={this.handleReload} className="ui-btn-primary">
                {i18n.t('errors.boundaryReload')}
              </button>
              <button type="button" onClick={this.handleGoHome} className="ui-btn-secondary">
                {i18n.t('errors.boundaryHome')}
              </button>
            </div>
          </div>
        </main>
      );
    }

    return this.props.children;
  }
}
