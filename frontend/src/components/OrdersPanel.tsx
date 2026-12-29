import { useEffect, useState } from "react";
import axios from "axios";
import { api } from "../api/client";
import { commissionText, dollars } from "../format";

export type Order = {
  id: string;
  storeName: string;
  status: "Placed" | "Fulfilled" | "Cancelled";
  subtotalCents: number;
  platformFeeCents: number;
  createdAtUtc: string;
  lines: { productName: string; unitPriceCents: number; quantity: number }[];
};
type SalesReport = {
  orderCount: number;
  grossCents: number;
  platformFeeCents: number;
  netCents: number;
  commissionBasisPoints: number;
  commissionFlatFeeCents: number;
  orders: Order[];
};

type Props = { hasStore: boolean; version: number; onChanged: () => void };

export function OrdersPanel({ hasStore, version, onChanged }: Props) {
  const [purchases, setPurchases] = useState<Order[] | null>(null);
  const [sales, setSales] = useState<SalesReport | null>(null);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let active = true;
    setError("");
    Promise.all([
      api.get<Order[]>("/api/marketplace/orders"),
      hasStore ? api.get<SalesReport>("/api/marketplace/store/orders") : null,
    ])
      .then(([mine, sold]) => {
        if (!active) return;
        setPurchases(mine.data);
        setSales(sold?.data ?? null);
      })
      .catch(() => { if (active) setError("Orders could not be loaded."); });
    return () => { active = false; };
  }, [hasStore, version]);

  async function update(path: string, success: string) {
    setBusy(true);
    setMessage("");
    try {
      await api.post(path);
      setMessage(success);
    } catch (failure) {
      setMessage(axios.isAxiosError(failure) && failure.response?.status === 409
        ? "The order changed. The list has been refreshed."
        : "The order could not be updated.");
    } finally {
      setBusy(false);
      onChanged();
    }
  }

  function cancel(order: Order) {
    if (window.confirm(`Cancel this order from ${order.storeName}?`))
      void update(`/api/marketplace/orders/${order.id}/cancel`, "Order cancelled and stock returned.");
  }

  function orderCard(order: Order, asSeller: boolean) {
    return (
      <article className="mt-3 rounded-lg bg-ink p-4" key={order.id}>
        <div className="flex flex-wrap items-center justify-between gap-2">
          <p className="wrap-anywhere font-medium">{asSeller ? `Order ${order.id.slice(0, 8)}` : order.storeName}</p>
          <p className="text-xs text-accent">{order.status}</p>
        </div>
        <ul className="mt-2 text-sm text-slate-400">
          {order.lines.map((line, index) => (
            <li className="wrap-anywhere" key={index}>{line.quantity} × {line.productName} at {dollars(line.unitPriceCents)}</li>
          ))}
        </ul>
        <p className="mt-2 text-sm">
          Total {dollars(order.subtotalCents)} USD{asSeller && ` · platform fee ${dollars(order.platformFeeCents)}`}
        </p>
        {order.status === "Placed" && (
          <div className="mt-3 flex flex-wrap gap-2">
            {asSeller && <button className="button-secondary" disabled={busy} onClick={() => void update(`/api/marketplace/store/orders/${order.id}/fulfill`, "Order marked fulfilled.")}>Mark fulfilled</button>}
            <button className="button-secondary" disabled={busy} onClick={() => cancel(order)}>Cancel order</button>
          </div>
        )}
      </article>
    );
  }

  return (
    <section className="panel mt-5 p-6 sm:p-8">
      <p className="eyebrow">Orders</p>
      <h2 className="mt-2 text-lg font-semibold">Test orders</h2>
      <p className="mt-2 text-sm text-slate-400">No payment is taken and nothing is shipped or delivered. The latest 50 orders are shown.</p>
      {error && <p className="mt-3 text-sm text-red-300" role="alert">{error}</p>}
      {message && <p className="mt-3 text-sm text-slate-300" role="status">{message}</p>}
      <div className="mt-4 grid items-start gap-5 md:grid-cols-2">
        <div className="min-w-0">
          <h3 className="font-semibold">My purchases</h3>
          {purchases?.length === 0 && <p className="mt-3 text-sm text-slate-400">No purchases yet.</p>}
          {purchases?.map((order) => orderCard(order, false))}
        </div>
        {hasStore && (
          <div className="min-w-0">
            <h3 className="font-semibold">My sales</h3>
            {sales && (
              <p className="mt-2 text-sm text-slate-400">
                Platform commission on new orders: {commissionText(sales.commissionBasisPoints, sales.commissionFlatFeeCents, true)} per sale.
              </p>
            )}
            {sales && (
              <dl className="mt-3 grid grid-cols-2 gap-3 text-sm">
                {[
                  ["Active orders", String(sales.orderCount)],
                  ["Gross sales", dollars(sales.grossCents)],
                  ["Platform fees", dollars(sales.platformFeeCents)],
                  ["Net to you", dollars(sales.netCents)],
                ].map(([label, value]) => (
                  <div className="rounded-lg bg-ink p-3" key={label}>
                    <dt className="text-slate-400">{label}</dt>
                    <dd className="mt-1 font-semibold">{value}</dd>
                  </div>
                ))}
              </dl>
            )}
            {sales?.orders.map((order) => orderCard(order, true))}
          </div>
        )}
      </div>
    </section>
  );
}
