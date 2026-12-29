import { type FormEvent, useState } from "react";
import { api } from "../../api/client";
import { Field, Status, Table, useChange, useLoad, when } from "./common";

type UserRow = { id: string; userName: string; email: string | null; isSuspended: boolean; mfaEnabled: boolean; isAdmin: boolean };
type UserDetail = UserRow & {
  phoneNumber: string | null;
  lockedUntilUtc: string | null;
  failedAttempts: number;
  signInProviders: string[];
  practiceCredits: number;
  wallets: { network: string; publicAddress: string; createdAtUtc: string }[];
  storeName: string | null;
  purchases: number;
  sales: number;
  lotteryTickets: number;
};

export function UsersTab() {
  const [term, setTerm] = useState("");
  const [query, setQuery] = useState({ search: "", skip: 0 });
  const [selected, setSelected] = useState<string | null>(null);
  const users = useLoad<{ items: UserRow[]; hasMore: boolean }>(
    `/api/admin/users?search=${encodeURIComponent(query.search)}&skip=${query.skip}`);

  function search(event: FormEvent) {
    event.preventDefault();
    setSelected(null);
    setQuery({ search: term, skip: 0 });
  }

  return (
    <div className="grid gap-6">
      <section className="panel p-6">
        <form className="mb-4 flex flex-wrap gap-3" onSubmit={search}>
          <input aria-label="Search users" className="field max-w-sm" maxLength={256} placeholder="Email, username or user ID"
            value={term} onChange={(event) => setTerm(event.target.value)} />
          <button className="button-primary" type="submit">Search</button>
        </form>
        <Status error={users.error} loading={!users.data} />
        {users.data && (
          <>
            <Table headings={["Account", "Status", ""]}>
              {users.data.items.map((user) => (
                <tr key={user.id}>
                  <td className="wrap-anywhere">{user.email ?? user.userName}</td>
                  <td>
                    {[user.isSuspended ? "Suspended" : "Active", user.isAdmin && "Admin", user.mfaEnabled ? "MFA on" : "MFA not set up"]
                      .filter(Boolean).join(" · ")}
                  </td>
                  <td><button className="button-secondary" onClick={() => setSelected(user.id)}>Manage</button></td>
                </tr>
              ))}
            </Table>
            {users.data.items.length === 0 && <p className="mt-3 text-sm text-slate-400">No accounts found.</p>}
            <div className="mt-4 flex gap-3">
              {query.skip > 0 && <button className="button-secondary" onClick={() => setQuery({ ...query, skip: query.skip - 50 })}>Previous</button>}
              {users.data.hasMore && <button className="button-secondary" onClick={() => setQuery({ ...query, skip: query.skip + 50 })}>Next</button>}
            </div>
          </>
        )}
      </section>
      {selected && <UserPanel key={selected} id={selected} onChanged={users.load} />}
    </div>
  );
}

function UserPanel({ id, onChanged }: { id: string; onChanged: () => Promise<void> }) {
  const change = useChange();
  const { data: user, error, load } = useLoad<UserDetail>(`/api/admin/users/${id}`);
  const [delta, setDelta] = useState("");

  async function apply(title: string, send: (reason: string) => Promise<unknown>) {
    const saved = await change(title, send);
    if (saved) await Promise.all([load(), onChanged()]);
    return saved;
  }

  if (!user) return <Status error={error} loading />;

  const action = (name: string, label: string) => (
    <button className="button-secondary" onClick={() => apply(label, (reason) => api.post(`/api/admin/users/${id}/actions`, { action: name, reason }))}>
      {label}
    </button>
  );

  function saveProfile(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    void apply("Correct profile", (reason) => api.put(`/api/admin/users/${id}/profile`, {
      userName: form.get("userName"), email: form.get("email"), phoneNumber: form.get("phoneNumber"), reason,
    }));
  }

  async function adjust(event: FormEvent) {
    event.preventDefault();
    const amount = Number(delta);
    if (await apply("Adjust practice credits", (reason) => api.post(`/api/admin/users/${id}/credits`, { delta: amount, reason })))
      setDelta("");
  }

  return (
    <section className="panel grid gap-6 p-6" aria-label="Selected account">
      <div>
        <h2 className="wrap-anywhere text-lg font-semibold">{user.email ?? user.userName}</h2>
        <p className="wrap-anywhere text-sm text-slate-400">
          ID {user.id} · signs in with {user.signInProviders.join(", ") || "no provider"} · {user.isSuspended ? "suspended" : "active"}
          {user.lockedUntilUtc && ` · locked until ${when(user.lockedUntilUtc)}`} · {user.failedAttempts} failed MFA attempts
        </p>
        <p className="text-sm text-slate-400">
          Store: {user.storeName ?? "none"} · {user.purchases} purchases · {user.sales} sales · {user.lotteryTickets} lottery tickets
        </p>
        {user.wallets.map((wallet) => (
          <p className="wrap-anywhere text-sm text-slate-400" key={wallet.publicAddress}>
            {wallet.network} wallet {wallet.publicAddress}, created {when(wallet.createdAtUtc)}
          </p>
        ))}
      </div>

      <div className="flex flex-wrap gap-3">
        {user.isSuspended ? action("restore", "Restore account") : action("suspend", "Suspend account")}
        {action("unlock", "Unlock sign-in")}
        {action("reset-mfa", "Reset authenticator")}
        {user.isAdmin ? action("revoke-admin", "Remove admin role") : action("grant-admin", "Make administrator")}
      </div>

      <form className="grid gap-4 sm:grid-cols-3" onSubmit={saveProfile} key={`${user.userName}|${user.email}|${user.phoneNumber}`}>
        <Field label="Username"><input className="field" name="userName" defaultValue={user.userName} required maxLength={64} /></Field>
        <Field label="Email"><input className="field" name="email" type="email" defaultValue={user.email ?? ""} maxLength={256} /></Field>
        <Field label="Phone"><input className="field" name="phoneNumber" defaultValue={user.phoneNumber ?? ""} maxLength={32} /></Field>
        <button className="button-primary sm:col-span-3 sm:justify-self-start" type="submit">Save profile</button>
      </form>

      <form className="flex flex-wrap items-end gap-3" onSubmit={adjust}>
        <Field label={`Practice credits: ${user.practiceCredits}. Add or remove`}>
          <input className="field" type="number" step="1" required value={delta} onChange={(event) => setDelta(event.target.value)} />
        </Field>
        <button className="button-primary" type="submit">Adjust credits</button>
      </form>
    </section>
  );
}
