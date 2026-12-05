import { Component, type ErrorInfo, type ReactNode } from "react";
import type { ClientErrorReporter } from "./clientErrors";

export interface ClientErrorBoundaryProps {
  /** The reporter (from `installClientErrorReporting`). */
  reporter: ClientErrorReporter;
  /** What to show after an error. */
  fallback: ReactNode;
  children?: ReactNode;
}

/** The `onError` of an existing boundary, or React's `onCaughtError`: reports a render error with its component stack. */
export function reportRenderError(reporter: ClientErrorReporter) {
  return (error: unknown, info?: { componentStack?: string | null }) =>
    reporter.report(error, "error-boundary", info?.componentStack ?? undefined);
}

/** A React error boundary that reports the error to the BFF and shows `fallback`. */
export class ClientErrorBoundary extends Component<ClientErrorBoundaryProps, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    reportRenderError(this.props.reporter)(error, info);
  }

  render() {
    return this.state.failed ? this.props.fallback : this.props.children;
  }
}
