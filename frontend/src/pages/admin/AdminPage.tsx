import { type FormEvent, useRef, useState } from "react";
import { Navigate } from "react-router-dom";
import { useAppConfig } from "../../appConfig";
import { AppHeader } from "../../components/AppHeader";
import { Modal } from "../../components/Modal";
import { ChangeContext, errorText, Field, type Change } from "./common";
import { LogsTab } from "./LogsTab";
import { AuditTab, CatalogTab, LotteriesTab, OrdersTab, OverviewTab } from "./OperationsTabs";
import { SettingsTab } from "./SettingsTab";
import { UsersTab } from "./UsersTab";

const tabs = {
  Overview: OverviewTab,
  Users: UsersTab,
  Settings: SettingsTab,
  Orders: OrdersTab,
  Catalog: CatalogTab,
  Lotteries: LotteriesTab,
  "Audit log": AuditTab,
  Logs: LogsTab,
};

type Pending = { title: string; send: (reason: string) => Promise<unknown> };

export function AdminPage() {
  const { isAdmin, adminChecked } = useAppConfig();
  const [tab, setTab] = useState<keyof typeof tabs>("Overview");
  const [pending, setPending] = useState<Pending | null>(null);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);
  const done = useRef<(saved: boolean) => void>(() => {});

  const change: Change = (title, send) => {
    setPending({ title, send });
    setReason("");
    setError("");
    setMessage("");
    return new Promise((resolve) => { done.current = resolve; });
  };

  function close(saved: boolean) {
    setPending(null);
    done.current(saved);
  }

  async function confirm(event: FormEvent) {
    event.preventDefault();
    if (!pending) return;
    setBusy(true);
    try {
      await pending.send(reason);
      setMessage(`${pending.title}: saved.`);
      close(true);
    } catch (failure) {
      setError(errorText(failure, "The change could not be saved."));
    } finally {
      setBusy(false);
    }
  }

  if (!adminChecked) return <><AppHeader /><main className="page-shell"><p className="text-slate-400">Checking access…</p></main></>;
  // The API enforces the role; this only keeps the screen away from other users.
  if (!isAdmin) return <Navigate to="/wallet" replace />;

  const Current = tabs[tab];
  return (
    <>
      <AppHeader />
      <main className="page-shell">
        <p className="eyebrow">Administration</p>
        <h1 className="page-title mt-2">Admin console</h1>
        <p className="page-description mt-2">Every change asks for a reason and is recorded in the audit log.</p>
        <div className="my-6 flex flex-wrap gap-2" role="tablist" aria-label="Admin sections">
          {(Object.keys(tabs) as (keyof typeof tabs)[]).map((name) => (
            <button aria-selected={name === tab} className={name === tab ? "button-primary" : "button-secondary"} key={name}
              onClick={() => { setTab(name); setMessage(""); }} role="tab">
              {name}
            </button>
          ))}
        </div>
        {message && <p className="mb-4 text-sm text-accent" role="status">{message}</p>}
        <ChangeContext.Provider value={change}><Current /></ChangeContext.Provider>
      </main>
      {pending && (
        <Modal title={pending.title} onClose={() => close(false)}>
          <form className="grid gap-4" onSubmit={confirm}>
            <Field label="Reason for this change">
              <textarea autoFocus className="field" required minLength={5} maxLength={500} value={reason}
                onChange={(event) => setReason(event.target.value)} />
            </Field>
            {error && <p className="text-sm text-red-300" role="alert">{error}</p>}
            <button className="button-primary" disabled={busy} type="submit">{busy ? "Saving…" : "Confirm change"}</button>
          </form>
        </Modal>
      )}
    </>
  );
}
