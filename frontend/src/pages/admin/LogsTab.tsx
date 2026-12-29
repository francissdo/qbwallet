import { type FormEvent, useState } from "react";
import { api } from "../../api/client";
import { errorText, Field, Status, Table, useChange, useLoad, when } from "./common";

type Entry = {
  id: string; atUtc: string; level: string; category: string; message: string; exception: string | null;
  traceId: string | null; userId: string | null; path: string | null; server: string;
};

type Health = {
  databaseAvailable: boolean; vaultAvailable: boolean; waitingFiles: number; waitingBytes: number;
  droppedEntries: number; discardedFiles: number; alertRecipients: number; lastAlert: string | null;
};

type LogSettings = {
  minimumLevel: string; frameworkLevel: string; logAllRequests: boolean; slowRequestMs: number; retentionDays: number;
  maxSpoolMegabytes: number; databaseCheckSeconds: number; alertsEnabled: boolean; alertAdministrators: boolean;
  alertRecipients: string[];
  smtp: { host: string; port: number; security: string; username: string; from: string; password: string };
};

type Stored = { settings: LogSettings; hasPassword: boolean; version: number; levels: string[]; securityModes: string[] };

export function LogsTab() {
  const settings = useLoad<Stored>("/api/admin/logs/settings");
  return (
    <div className="grid gap-6">
      <HealthPanel />
      <Entries />
      {settings.data
        ? <SettingsForm key={settings.data.version} stored={settings.data} reload={settings.load} />
        : <Status error={settings.error} loading />}
    </div>
  );
}

function HealthPanel() {
  const { data, error, load } = useLoad<Health>("/api/admin/logs/status");
  const [result, setResult] = useState("");

  async function testEmail() {
    setResult("Sending…");
    try {
      const response = await api.post<{ result: string }>("/api/admin/logs/test-email");
      setResult(response.data.result);
      await load();
    } catch (failure) {
      setResult(errorText(failure, "The test email could not be sent."));
    }
  }

  if (!data) return <Status error={error} loading />;
  return (
    <section className="panel grid gap-3 p-6 text-sm" aria-label="Logging status">
      <h2 className="text-lg font-semibold">Status</h2>
      <p>Database: {data.databaseAvailable ? "online" : "offline"} · Vault: {data.vaultAvailable ? "online" : "offline"}</p>
      <p>
        Waiting on this server: {data.waitingFiles} file(s), {Math.ceil(data.waitingBytes / 1024)} KB · Lost because a
        limit was reached: {data.droppedEntries} entries, {data.discardedFiles} files
      </p>
      <p>Alert recipients: {data.alertRecipients} · Last alert: {data.lastAlert ?? "none since start"}</p>
      <div className="flex flex-wrap items-center gap-3">
        <button className="button-secondary" type="button" onClick={() => void load()}>Refresh status</button>
        <button className="button-secondary" type="button" onClick={() => void testEmail()}>Send test email</button>
        {result && <span role="status">{result}</span>}
      </div>
    </section>
  );
}

function Entries() {
  const [filter, setFilter] = useState({ level: "Warning", search: "", skip: 0 });
  const [search, setSearch] = useState("");
  const query = new URLSearchParams({ level: filter.level, search: filter.search, skip: String(filter.skip) });
  const { data, error, load } = useLoad<{ items: Entry[]; hasMore: boolean }>(`/api/admin/logs?${query}`);

  function apply(event: FormEvent) {
    event.preventDefault();
    if (search === filter.search && filter.skip === 0) void load();
    else setFilter({ ...filter, search, skip: 0 });
  }

  return (
    <section className="panel grid gap-4 p-6" aria-label="Log entries">
      <h2 className="text-lg font-semibold">Log entries</h2>
      <form className="flex flex-wrap items-end gap-3" onSubmit={apply}>
        <Field label="Show">
          <select className="field" value={filter.level} onChange={(event) => setFilter({ ...filter, level: event.target.value, skip: 0 })}>
            <option value="">Everything</option>
            <option value="Information">Information and above</option>
            <option value="Warning">Warnings and errors</option>
            <option value="Error">Errors only</option>
          </select>
        </Field>
        <Field label="Search text, path, trace or user ID">
          <input className="field" maxLength={100} value={search} onChange={(event) => setSearch(event.target.value)} />
        </Field>
        <button className="button-primary" type="submit">Search</button>
      </form>
      <Status error={error} loading={!data} />
      {data && (data.items.length === 0
        ? <p className="text-sm text-slate-400">No matching entries.</p>
        : (
          <Table headings={["Time", "Level", "Event"]}>
            {data.items.map((entry) => (
              <tr key={entry.id}>
                <td className="whitespace-nowrap">{when(entry.atUtc)}</td>
                <td>{entry.level}</td>
                <td className="break-all">
                  <p className="line-clamp-3">{entry.message}</p>
                  <details className="mt-1 text-xs text-slate-400">
                    <summary>Details</summary>
                    <p className="whitespace-pre-wrap">{entry.message}</p>
                    <p>{entry.category} · {entry.server}</p>
                    {entry.userId && <p>User {entry.userId}</p>}
                    {entry.traceId && <p>Trace {entry.traceId}</p>}
                    {entry.exception && <pre className="whitespace-pre-wrap">{entry.exception}</pre>}
                  </details>
                </td>
              </tr>
            ))}
          </Table>
        ))}
      <div className="flex gap-3">
        <button className="button-secondary" type="button" disabled={filter.skip === 0}
          onClick={() => setFilter({ ...filter, skip: Math.max(0, filter.skip - 100) })}>Newer</button>
        <button className="button-secondary" type="button" disabled={!data?.hasMore}
          onClick={() => setFilter({ ...filter, skip: filter.skip + 100 })}>Older</button>
      </div>
    </section>
  );
}

function SettingsForm({ stored, reload }: { stored: Stored; reload: () => Promise<void> }) {
  const change = useChange();
  const [form, setForm] = useState(stored.settings);
  const [recipients, setRecipients] = useState(stored.settings.alertRecipients.join(", "));
  const [password, setPassword] = useState("");
  const set = (values: Partial<LogSettings>) => setForm((previous) => ({ ...previous, ...values }));
  const smtp = (values: Partial<LogSettings["smtp"]>) => setForm((previous) => ({ ...previous, smtp: { ...previous.smtp, ...values } }));

  async function save(event: FormEvent) {
    event.preventDefault();
    const settings = { ...form, alertRecipients: recipients.split(/[\s,;]+/).filter(Boolean) };
    if (await change("Save logging settings", (reason) =>
      api.put("/api/admin/logs/settings", { settings, password: password || null, version: stored.version, reason })))
      await reload();
  }

  const number = (key: "slowRequestMs" | "retentionDays" | "maxSpoolMegabytes" | "databaseCheckSeconds", label: string, min: number, max: number) => (
    <Field label={label}>
      <input className="field" type="number" required min={min} max={max} value={form[key]}
        onChange={(event) => set({ [key]: Number(event.target.value) })} />
    </Field>
  );
  const level = (key: "minimumLevel" | "frameworkLevel", label: string) => (
    <Field label={label}>
      <select className="field" value={form[key]} onChange={(event) => set({ [key]: event.target.value })}>
        {stored.levels.map((name) => <option key={name} value={name}>{name}</option>)}
      </select>
    </Field>
  );
  const toggle = (key: "logAllRequests" | "alertsEnabled" | "alertAdministrators", label: string) => (
    <label className="flex items-center gap-2 text-sm">
      <input type="checkbox" checked={form[key]} onChange={(event) => set({ [key]: event.target.checked })} />
      {label}
    </label>
  );

  return (
    <form className="panel grid gap-4 p-6" onSubmit={save} aria-label="Logging settings">
      <h2 className="text-lg font-semibold">Logging settings</h2>
      <p className="text-xs text-slate-400">Saved in Vault. Other API servers pick up changes within a few seconds.</p>
      <div className="grid gap-4 sm:grid-cols-3">
        {level("minimumLevel", "Application log level")}
        {level("frameworkLevel", "Framework log level")}
        {number("slowRequestMs", "Slow request (ms)", 100, 600000)}
        {number("retentionDays", "Keep entries (days)", 1, 3650)}
        {number("maxSpoolMegabytes", "Local backlog limit (MB)", 1, 10000)}
        {number("databaseCheckSeconds", "Database check (seconds)", 5, 3600)}
      </div>
      {toggle("logAllRequests", "Log read requests too")}
      <h3 className="font-semibold">Outage alerts</h3>
      <div className="flex flex-wrap gap-5">
        {toggle("alertsEnabled", "Email alerts on")}
        {toggle("alertAdministrators", "Include all administrators")}
      </div>
      <Field label="Other recipients (comma separated)">
        <input className="field" value={recipients} onChange={(event) => setRecipients(event.target.value)} />
      </Field>
      <div className="grid gap-4 sm:grid-cols-3">
        <Field label="Mail server">
          <input className="field" maxLength={255} placeholder="smtp.example.com" value={form.smtp.host} onChange={(event) => smtp({ host: event.target.value })} />
        </Field>
        <Field label="Port">
          <input className="field" type="number" min="1" max="65535" required value={form.smtp.port} onChange={(event) => smtp({ port: Number(event.target.value) })} />
        </Field>
        <Field label="Security">
          <select className="field" value={form.smtp.security} onChange={(event) => smtp({ security: event.target.value })}>
            {stored.securityModes.map((mode) => <option key={mode} value={mode}>{mode}</option>)}
          </select>
        </Field>
        <Field label="From address">
          <input className="field" type="email" value={form.smtp.from} onChange={(event) => smtp({ from: event.target.value })} />
        </Field>
        <Field label="User name">
          <input className="field" autoComplete="off" value={form.smtp.username} onChange={(event) => smtp({ username: event.target.value })} />
        </Field>
        <Field label={stored.hasPassword ? "Password (blank keeps the saved one)" : "Password"}>
          <input className="field" type="password" autoComplete="new-password" value={password} onChange={(event) => setPassword(event.target.value)} />
        </Field>
      </div>
      <button className="button-primary justify-self-start" type="submit">Save logging settings</button>
    </form>
  );
}
