import createClient, { type Middleware } from "openapi-fetch";
import { useTenantStore } from "@/stores/tenant-store";

export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  errorCode?: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export class ApiError extends Error {
  status: number;
  errorCode: string;
  problem: ProblemDetails;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail || problem.title || `API error ${status}`);
    this.status = status;
    this.errorCode = problem.errorCode ?? "api.error";
    this.problem = problem;
  }
}

const baseUrl = process.env.NEXT_PUBLIC_API_URL ?? "http://localhost:5000";

const authMiddleware: Middleware = {
  async onRequest({ request }) {
    const token = useTenantStore.getState().accessToken;
    if (token) {
      request.headers.set("Authorization", `Bearer ${token}`);
    }
    if (
      request.url.includes("/api/v1/auth/refresh") ||
      request.url.includes("/api/v1/auth/logout")
    ) {
      request.headers.set("X-CSRF-Protection", "1");
    }
    return request;
  },
};

export const apiClient = createClient<Record<string, never>>({
  baseUrl,
  credentials: "include",
});

apiClient.use(authMiddleware);

export async function apiRequest<T>(
  path: string,
  init: RequestInit = {},
): Promise<T> {
  const token = useTenantStore.getState().accessToken;
  const headers = new Headers(init.headers);
  if (token) {
    headers.set("Authorization", `Bearer ${token}`);
  }
  if (init.body && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }
  if (path.includes("/auth/refresh") || path.includes("/auth/logout")) {
    headers.set("X-CSRF-Protection", "1");
  }

  const res = await fetch(`${baseUrl}${path}`, {
    ...init,
    headers,
    credentials: "include",
  });

  if (!res.ok) {
    let problem: ProblemDetails = {};
    try {
      problem = (await res.json()) as ProblemDetails;
    } catch {
      problem = { title: res.statusText, status: res.status };
    }
    throw new ApiError(res.status, problem);
  }

  if (res.status === 204) {
    return undefined as T;
  }
  return (await res.json()) as T;
}
