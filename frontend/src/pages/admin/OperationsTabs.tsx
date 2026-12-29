import { type FormEvent, useState } from "react";
import { api } from "../../api/client";
import { dollars } from "../../format";
import { Field, Status, Table, useChange, useLoad, when } from "./common";

type Overview = {
  users: number; suspendedUsers: number; wallets: number; stores: number; orders: number;
  salesCents: number; salesCommissionCents: number; openLotteries: number; lotteryCommissionCredits: number;
};
type Order = { id: string; storeName: string; buyer: string | null; status: string; subtotalCents: number; platformFeeCents: number; createdAtUtc: string };
type Product = {
  id: string; storeId: string; storeName: string; storeDescription: string; name: string; description: string;
  priceCents: number; stock: number; revision: string;
};
type LotteryRow = { id: string; title: string; status: string; ticketPrice: number; ticketsSold: number; ticketCount: number; createdAtUtc: string };
type AuditRow = { id: number; atUtc: string; admin: string; action: string; targetType: string; targetId: string; details: string; reason: string };

export function OverviewTab() {
  const { data, error } = useLoad<Overview>("/api/admin/overview");
  if (!data) return <Status error={error} loading />;
  const cards: [string, string | number][] = [
    ["Accounts", data.users], ["Suspended", data.suspendedUsers], ["Wallets", data.wallets], ["Stores", data.stores],
    ["Orders", data.orders], ["Sales (test)", dollars(data.salesCents)], ["Sales commission", dollars(data.salesCommissionCents)],
    ["Open lotteries", data.openLotteries], ["Lottery commission (credits)", data.lotteryCommissionCredits],
  ];
  return (
    <div className="grid gap-4 sm:grid-cols-3">
      {cards.map(([label, value]) => (
        <div className="panel p-5" key={label}>
          <p className="text-sm text-slate-400">{label}</p>
          <p className="mt-2 text-2xl font-semibold">{value}</p>
        </div>
      ))}
    </div>
  );
}

export function OrdersTab() {
  const change = useChange();
  const { data, error, load } = useLoad<Order[]>("/api/admin/orders");

  async function set(order: Order, status: string) {
    if (await change(`Mark order ${status.toLowerCase()}`, (reason) => api.post(`/api/admin/orders/${order.id}/status`, { status, reason })))
      await load();
  }

  const options: Record<string, string[]> = { Placed: ["Fulfilled", "Cancelled"], Fulfilled: ["Placed", "Cancelled"] };

  return (
    <section className="panel p-6">
      <Status error={error} loading={!data} />
      {data?.length === 0 && <p className="text-sm text-slate-400">No orders yet.</p>}
      {data && data.length > 0 && (
        <Table headings={["Placed", "Store", "Buyer", "Total", "Commission", "Status", "Correct to"]}>
          {data.map((order) => (
            <tr key={order.id}>
              <td>{when(order.createdAtUtc)}</td>
              <td>{order.storeName}</td>
              <td className="wrap-anywhere">{order.buyer ?? "Removed account"}</td>
              <td>{dollars(order.subtotalCents)}</td>
              <td>{dollars(order.platformFeeCents)}</td>
              <td>{order.status}</td>
              <td className="flex flex-wrap gap-2">
                {(options[order.status] ?? []).map((status) => (
                  <button className="button-secondary" key={status} onClick={() => set(order, status)}>{status}</button>
                ))}
              </td>
            </tr>
          ))}
        </Table>
      )}
    </section>
  );
}

export function CatalogTab() {
  const change = useChange();
  const [term, setTerm] = useState("");
  const [search, setSearch] = useState("");
  const [editing, setEditing] = useState<Product | null>(null);
  const { data, error, load } = useLoad<Product[]>(`/api/admin/products?search=${encodeURIComponent(search)}`);

  async function apply(title: string, send: (reason: string) => Promise<unknown>) {
    if (await change(title, send)) {
      setEditing(null);
      await load();
    }
  }

  function saveProduct(event: FormEvent<HTMLFormElement>, product: Product) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    void apply("Correct product", (reason) => api.put(`/api/admin/products/${product.id}`, {
      name: form.get("name"), description: form.get("description"), priceCents: Number(form.get("priceCents")),
      stock: Number(form.get("stock")), revision: product.revision, reason,
    }));
  }

  function saveStore(event: FormEvent<HTMLFormElement>, product: Product) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    void apply("Correct store", (reason) => api.put(`/api/admin/stores/${product.storeId}`, {
      name: form.get("storeName"), description: form.get("storeDescription"), reason,
    }));
  }

  return (
    <div className="grid gap-6">
      <section className="panel p-6">
        <form className="mb-4 flex flex-wrap gap-3" onSubmit={(event) => { event.preventDefault(); setEditing(null); setSearch(term); }}>
          <input aria-label="Search catalog" className="field max-w-sm" maxLength={120} placeholder="Product or store name"
            value={term} onChange={(event) => setTerm(event.target.value)} />
          <button className="button-primary" type="submit">Search</button>
        </form>
        <Status error={error} loading={!data} />
        {data?.length === 0 && <p className="text-sm text-slate-400">No products found.</p>}
        {data && data.length > 0 && (
          <Table headings={["Product", "Store", "Price", "Stock", ""]}>
            {data.map((product) => (
              <tr key={product.id}>
                <td>{product.name}</td>
                <td>{product.storeName}</td>
                <td>{dollars(product.priceCents)}</td>
                <td>{product.stock}</td>
                <td><button className="button-secondary" onClick={() => setEditing(product)}>Correct</button></td>
              </tr>
            ))}
          </Table>
        )}
      </section>
      {editing && (
        <section className="panel grid gap-6 p-6" key={editing.id}>
          <form className="grid gap-4 sm:grid-cols-3" aria-label="Product correction" onSubmit={(event) => saveProduct(event, editing)}>
            <Field label="Product name"><input className="field" name="name" required maxLength={120} defaultValue={editing.name} /></Field>
            <Field label="Price (US cents)"><input className="field" name="priceCents" type="number" min="1" required defaultValue={editing.priceCents} /></Field>
            <Field label="Stock"><input className="field" name="stock" type="number" min="0" required defaultValue={editing.stock} /></Field>
            <div className="sm:col-span-3">
              <Field label="Product description"><textarea className="field" name="description" maxLength={4000} defaultValue={editing.description} /></Field>
            </div>
            <div className="flex flex-wrap gap-3 sm:col-span-3">
              <button className="button-primary" type="submit">Save product</button>
              <button className="button-secondary" type="button"
                onClick={() => apply("Remove product", (reason) => api.delete(`/api/admin/products/${editing.id}`, { params: { reason } }))}>
                Remove product
              </button>
            </div>
          </form>
          <form className="grid gap-4" aria-label="Store correction" onSubmit={(event) => saveStore(event, editing)}>
            <Field label="Store name"><input className="field" name="storeName" required maxLength={100} defaultValue={editing.storeName} /></Field>
            <Field label="Store description"><textarea className="field" name="storeDescription" maxLength={2000} defaultValue={editing.storeDescription} /></Field>
            <button className="button-primary justify-self-start" type="submit">Save store</button>
          </form>
        </section>
      )}
    </div>
  );
}

export function LotteriesTab() {
  const change = useChange();
  const { data, error, load } = useLoad<LotteryRow[]>("/api/admin/lotteries");

  async function cancel(id: string) {
    if (await change("Cancel lottery and refund", (reason) => api.post(`/api/admin/lotteries/${id}/cancel`, { reason })))
      await load();
  }

  return (
    <section className="panel p-6">
      <Status error={error} loading={!data} />
      {data?.length === 0 && <p className="text-sm text-slate-400">No lotteries yet.</p>}
      {data && data.length > 0 && (
        <Table headings={["Created", "Title", "Ticket", "Sold", "Status", ""]}>
          {data.map((lottery) => (
            <tr key={lottery.id}>
              <td>{when(lottery.createdAtUtc)}</td>
              <td>{lottery.title}</td>
              <td>{lottery.ticketPrice}</td>
              <td>{lottery.ticketsSold}/{lottery.ticketCount}</td>
              <td>{lottery.status}</td>
              <td>{lottery.status === "Open" && <button className="button-secondary" onClick={() => cancel(lottery.id)}>Cancel and refund</button>}</td>
            </tr>
          ))}
        </Table>
      )}
    </section>
  );
}

export function AuditTab() {
  const [skip, setSkip] = useState(0);
  const { data, error } = useLoad<{ items: AuditRow[]; hasMore: boolean }>(`/api/admin/audit?skip=${skip}`);

  return (
    <section className="panel p-6">
      <Status error={error} loading={!data} />
      {data?.items.length === 0 && <p className="text-sm text-slate-400">No administrative changes yet.</p>}
      {data && data.items.length > 0 && (
        <Table headings={["When", "Administrator", "Change", "Details", "Reason"]}>
          {data.items.map((entry) => (
            <tr key={entry.id}>
              <td>{when(entry.atUtc)}</td>
              <td className="wrap-anywhere">{entry.admin}</td>
              <td>{entry.action}<br /><span className="wrap-anywhere text-slate-400">{entry.targetType} {entry.targetId}</span></td>
              <td className="wrap-anywhere">{entry.details}</td>
              <td className="wrap-anywhere">{entry.reason}</td>
            </tr>
          ))}
        </Table>
      )}
      <div className="mt-4 flex gap-3">
        {skip > 0 && <button className="button-secondary" onClick={() => setSkip(skip - 50)}>Newer</button>}
        {data?.hasMore && <button className="button-secondary" onClick={() => setSkip(skip + 50)}>Older</button>}
      </div>
    </section>
  );
}
