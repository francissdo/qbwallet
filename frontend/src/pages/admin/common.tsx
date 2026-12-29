import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import axios from "axios";
import { api } from "../../api/client";

/** Asks for a reason, sends the change and reports the outcome. Resolves true when it was saved. */
export type Change = (title: string, send: (reason: string) => Promise<unknown>) => Promise<boolean>;

export const ChangeContext = createContext<Change>(async () => false);
export const useChange = () => useContext(ChangeContext);

export function errorText(error: unknown, fallback: string) {
  return axios.isAxiosError(error) ? (error.response?.data as { error?: string })?.error ?? fallback : fallback;
}

export function useLoad<T>(path: string) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState("");

  const load = useCallback(async () => {
    try {
      const response = await api.get<T>(path);
      setData(response.data);
      setError("");
    } catch (failure) {
      setData(null);
      setError(errorText(failure, "Could not load this information."));
    }
  }, [path]);

  useEffect(() => { void load(); }, [load]);
  return { data, error, load };
}

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return <label className="grid gap-1.5 text-sm font-medium">{label}{children}</label>;
}

export function Status({ error, loading }: { error: string; loading: boolean }) {
  if (error) return <p className="text-sm text-red-300" role="alert">{error}</p>;
  return loading ? <p className="text-sm text-slate-400">Loading…</p> : null;
}

export function Table({ headings, children }: { headings: string[]; children: ReactNode }) {
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-sm">
        <thead className="text-slate-400">
          <tr>{headings.map((heading) => <th className="py-2 pr-4 font-medium" key={heading}>{heading}</th>)}</tr>
        </thead>
        <tbody className="[&_td]:border-t [&_td]:border-slate-700/40 [&_td]:py-2.5 [&_td]:pr-4 [&_td]:align-top">{children}</tbody>
      </table>
    </div>
  );
}

export const when = (value: string) => new Date(value).toLocaleString();
