import { HttpErrorResponse } from '@angular/common/http';

/** RFC 7807 body returned by the API (with the EAS "code" extension). */
export interface ProblemBody {
  title?: string;
  status?: number;
  code?: string;
  errors?: Record<string, string[]>;
}

export function problemOf(error: unknown): ProblemBody | null {
  if (error instanceof HttpErrorResponse && error.error && typeof error.error === 'object') {
    return error.error as ProblemBody;
  }
  return null;
}

export function problemCode(error: unknown): string | null {
  return problemOf(error)?.code ?? null;
}

/** User-facing message: the API's safe ProblemDetails title, or a generic fallback. */
export function problemMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (error instanceof HttpErrorResponse && error.status === 0) {
    return 'Cannot reach the server. Check your connection and try again.';
  }
  const problem = problemOf(error);
  if (problem?.code === 'validation_failed' && problem.errors) {
    const first = Object.values(problem.errors).flat()[0];
    if (first) return first;
  }
  return problem?.title ?? fallback;
}
