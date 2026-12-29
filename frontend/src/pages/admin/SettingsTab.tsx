import { type FormEvent, useState } from "react";
import { api } from "../../api/client";
import { applyTheme, useAppConfig, type AppSettings } from "../../appConfig";
import { Field, Status, useChange, useLoad } from "./common";

type Settings = {
  app: AppSettings & { revision: string };
  themes: string[];
  commissions: { feature: string; rateBasisPoints: number; flatFee: number }[];
  lottery: { maxPool: number; startingCredits: number; expiryDays: number };
};

const featureNames: Record<string, string> = {
  MarketplaceSale: "Marketplace sales (flat amount in US cents)",
  LotteryWinnings: "Lottery prizes (flat amount in credits)",
};

export function SettingsTab() {
  const { data, error, load } = useLoad<Settings>("/api/admin/settings");
  if (!data) return <Status error={error} loading />;
  return (
    <div className="grid gap-6">
      <ApplicationForm key={data.app.revision} current={data.app} themes={data.themes} reload={load} />
      <CommissionForm commissions={data.commissions} reload={load} />
      <LotteryForm lottery={data.lottery} reload={load} />
    </div>
  );
}

function ApplicationForm({ current, themes, reload }: { current: Settings["app"]; themes: string[]; reload: () => Promise<void> }) {
  const change = useChange();
  const config = useAppConfig();
  const [form, setForm] = useState(current);
  const set = (values: Partial<Settings["app"]>) => setForm((previous) => ({ ...previous, ...values }));

  async function save(event: FormEvent) {
    event.preventDefault();
    if (await change("Save application settings", (reason) => api.put("/api/admin/settings/app", { ...form, reason })))
      await Promise.all([reload(), config.reload()]);
  }

  const toggle = (key: "marketplaceEnabled" | "lotteryEnabled" | "registrationOpen", label: string) => (
    <label className="flex items-center gap-2 text-sm">
      <input type="checkbox" checked={form[key]} onChange={(event) => set({ [key]: event.target.checked })} />
      {label}
    </label>
  );

  return (
    <form className="panel grid gap-4 p-6" onSubmit={save} aria-label="Application and theme">
      <h2 className="text-lg font-semibold">Application and theme</h2>
      <div className="grid gap-4 sm:grid-cols-3">
        <Field label="Application name">
          <input className="field" required maxLength={40} value={form.appName} onChange={(event) => set({ appName: event.target.value })} />
        </Field>
        <Field label="Theme">
          <select className="field" value={form.theme} onChange={(event) => set({ theme: event.target.value })}>
            {themes.map((theme) => <option key={theme} value={theme}>{theme}</option>)}
          </select>
        </Field>
        <Field label="Accent colour (blank uses the theme's)">
          <input className="field" pattern="#[0-9a-fA-F]{6}" placeholder="#65e1b5" value={form.accentColor ?? ""}
            onChange={(event) => set({ accentColor: event.target.value || null })} />
        </Field>
      </div>
      <Field label="Announcement shown to signed-in users">
        <textarea className="field" maxLength={500} rows={2} value={form.announcement} onChange={(event) => set({ announcement: event.target.value })} />
      </Field>
      <div className="flex flex-wrap gap-5">
        {toggle("marketplaceEnabled", "Marketplace on")}
        {toggle("lotteryEnabled", "Lottery on")}
        {toggle("registrationOpen", "New registrations open")}
      </div>
      <div className="flex flex-wrap gap-3">
        <button className="button-primary" type="submit">Save application settings</button>
        <button className="button-secondary" type="button" onClick={() => applyTheme(form)}>Preview theme</button>
        <button className="button-secondary" type="button" onClick={() => { setForm(current); applyTheme(current); }}>Discard</button>
      </div>
    </form>
  );
}

function CommissionForm({ commissions, reload }: { commissions: Settings["commissions"]; reload: () => Promise<void> }) {
  const change = useChange();

  async function save(event: FormEvent<HTMLFormElement>, feature: string) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const body = { rateBasisPoints: Math.round(Number(form.get("percent")) * 100), flatFee: Number(form.get("flatFee")) };
    if (await change("Change commission", (reason) => api.put(`/api/admin/settings/commissions/${feature}`, { ...body, reason })))
      await reload();
  }

  return (
    <section className="panel grid gap-4 p-6">
      <h2 className="text-lg font-semibold">Commission</h2>
      {commissions.map((item) => (
        <form className="flex flex-wrap items-end gap-3" key={`${item.feature}|${item.rateBasisPoints}|${item.flatFee}`}
          aria-label={item.feature} onSubmit={(event) => save(event, item.feature)}>
          <p className="w-full text-sm text-slate-400">{featureNames[item.feature] ?? item.feature}</p>
          <Field label="Percent"><input className="field" name="percent" type="number" min="0" max="100" step="0.01" required defaultValue={item.rateBasisPoints / 100} /></Field>
          <Field label="Flat amount"><input className="field" name="flatFee" type="number" min="0" step="1" required defaultValue={item.flatFee} /></Field>
          <button className="button-primary" type="submit">Save commission</button>
        </form>
      ))}
      <p className="text-xs text-slate-400">New rates apply to new orders and new lotteries. Existing ones keep their rate.</p>
    </section>
  );
}

function LotteryForm({ lottery, reload }: { lottery: Settings["lottery"]; reload: () => Promise<void> }) {
  const change = useChange();

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const body = {
      maxPool: Number(form.get("maxPool")),
      startingCredits: Number(form.get("startingCredits")),
      expiryDays: Number(form.get("expiryDays")),
    };
    if (await change("Change lottery limits", (reason) => api.put("/api/admin/settings/lottery", { ...body, reason })))
      await reload();
  }

  return (
    <form className="panel flex flex-wrap items-end gap-3 p-6" onSubmit={save} key={JSON.stringify(lottery)} aria-label="Lottery limits">
      <h2 className="w-full text-lg font-semibold">Lottery limits</h2>
      <Field label="Maximum pool"><input className="field" name="maxPool" type="number" min="2" required defaultValue={lottery.maxPool} /></Field>
      <Field label="Starting credits"><input className="field" name="startingCredits" type="number" min="0" required defaultValue={lottery.startingCredits} /></Field>
      <Field label="Days before expiry"><input className="field" name="expiryDays" type="number" min="1" max="3650" required defaultValue={lottery.expiryDays} /></Field>
      <button className="button-primary" type="submit">Save limits</button>
    </form>
  );
}
