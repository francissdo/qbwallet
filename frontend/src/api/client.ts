import axios from "axios";
import { getAccessToken } from "../auth/token";

export const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL ?? "http://localhost:5000",
  timeout: 15_000,
  headers: { "Content-Type": "application/json" },
});

api.interceptors.request.use((config) => {
  const token = getAccessToken();
  if (token) config.headers.Authorization = `Bearer ${token}`;
  return config;
});

/** True when the API has taken itself offline because it cannot reach its secret vault. */
export function isOffline(error: unknown) {
  return axios.isAxiosError(error) && error.response?.status === 503
    && (error.response.data as { offline?: boolean } | undefined)?.offline === true;
}

api.interceptors.response.use(
  (response) => response,
  (error: unknown) => {
    if (axios.isAxiosError(error) && error.response?.status === 401) {
      window.dispatchEvent(new Event("qbwallet:unauthorized"));
    }
    if (isOffline(error)) window.dispatchEvent(new Event("qbwallet:offline"));
    return Promise.reject(error);
  },
);
