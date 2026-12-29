import { type FormEvent, useCallback, useEffect, useRef, useState } from "react";
import axios from "axios";
import { api } from "../api/client";
import { AppHeader } from "../components/AppHeader";
import { commissionText } from "../format";
import { recomputeDraw } from "../lotteryDraw";

export type Lottery = {
  id: string;
  title: string;
  status: "Open" | "Drawn" | "Cancelled";
  ticketPrice: number;
  ticketCount: number;
  ticketsSold: number;
  maxTicketsPerUser: number;
  pool: number;
  prizePercents: number[];
  commissionBasisPoints: number;
  commissionFlatFee: number;
  seedHash: string;
  seed: string | null;
  myTickets: number[];
  winners: { place: number; ticketNumber: number; prize: number; commission: number; isMine: boolean }[];
  canCancel: boolean;
};
export type Lobby = {
  balance: number;
  maxPool: number;
  commissionBasisPoints: number;
  commissionFlatFee: number;
  disclaimerVersion: string;
  disclaimer: string[];
  lotteries: Lottery[];
};

const presets: Record<string, string> = {
  "Winner takes all": "100",
  "Two prizes (70 / 30)": "70,30",
  "Three prizes (60 / 30 / 10)": "60,30,10",
};

function parsePercents(text: string) {
  return text.split(",").map((part) => Number(part.trim()));
}

function prizeAmounts(pool: number, percents: number[]) {
  const amounts = percents.map((percent) => Math.floor((pool * percent) / 100));
  amounts[0] += pool - amounts.reduce((total, amount) => total + amount, 0);
  return amounts;
}

const places = (percents: number[]) => percents.map((percent, index) => `#${index + 1}: ${percent}%`).join(", ");

export function LotteryPage() {
  const [lobby, setLobby] = useState<Lobby | null>(null);
  const [accepted, setAccepted] = useState(false);
  const [error, setError] = useState("");
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      const { data } = await api.get<Lobby>("/api/lottery");
      setLobby(data);
      setError("");
    } catch {
      setError("Lotteries could not be loaded.");
    }
  }, []);

  useEffect(() => { void load(); }, [load]);

  async function send(path: string, body: object | undefined, success: string) {
    setBusy(true);
    setMessage("");
    try {
      await api.post(path, body);
      setMessage(success);
      return true;
    } catch (failure) {
      const detail = axios.isAxiosError<{ error?: string }>(failure) ? failure.response?.data?.error : undefined;
      setMessage(detail ?? "The request failed. Refresh and check your tickets before retrying.");
      return false;
    } finally {
      await load();
      setBusy(false);
    }
  }

  const open = lobby?.lotteries.filter((lottery) => lottery.status === "Open") ?? [];
  const closed = lobby?.lotteries.filter((lottery) => lottery.status !== "Open") ?? [];

  return (
    <>
      <AppHeader />
      <main className="page-shell">
        <div className="flex flex-wrap items-end justify-between gap-4">
          <div>
            <p className="eyebrow">Practice credits only</p>
            <h1 className="page-title mt-2">Pooled lottery</h1>
            <p className="page-description mt-2">Players fund the pool. It draws when every ticket is sold.</p>
          </div>
          {lobby && (
            <div className="flex items-center gap-3">
              <p className="rounded-xl border border-slate-700/40 bg-panel px-4 py-2.5 font-semibold">Practice credits: {lobby.balance}</p>
              <button className="button-secondary" disabled={busy} onClick={() => void load()}>Refresh</button>
            </div>
          )}
        </div>

        {error && <p className="mt-4 text-sm text-red-300" role="alert">{error}</p>}
        {lobby && (
          <>
            <section className="notice mt-6" aria-labelledby="disclaimer-title">
              <h2 className="font-semibold" id="disclaimer-title">Lottery disclaimer</h2>
              <ul className="mt-2 list-disc pl-5">
                {lobby.disclaimer.map((line) => <li key={line}>{line}</li>)}
                <li>Current platform commission: {commissionText(lobby.commissionBasisPoints, lobby.commissionFlatFee)} from each prize.</li>
              </ul>
              <label className="mt-3 flex items-start gap-2 font-semibold">
                <input type="checkbox" className="mt-1" checked={accepted} onChange={(event) => setAccepted(event.target.checked)} />
                I am 18 or older and I accept this disclaimer.
              </label>
            </section>

            {message && <p className="mt-4 text-sm text-slate-200" role="status">{message}</p>}

            <div className="mt-6 grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]">
              <SetupForm lobby={lobby} disabled={!accepted || busy} send={send} />
              <div className="min-w-0 space-y-4">
                <h2 className="text-lg font-semibold">Open lotteries</h2>
                {open.length === 0 && <p className="text-sm text-slate-400">No open lotteries. Start one.</p>}
                {open.map((lottery) => (
                  <LotteryCard key={lottery.id} lottery={lottery} version={lobby.disclaimerVersion}
                    accepted={accepted} busy={busy} send={send} />
                ))}
                {closed.length > 0 && <h2 className="pt-4 text-lg font-semibold">My finished lotteries</h2>}
                {closed.map((lottery) => (
                  <LotteryCard key={lottery.id} lottery={lottery} version={lobby.disclaimerVersion}
                    accepted={accepted} busy={busy} send={send} />
                ))}
              </div>
            </div>
          </>
        )}
      </main>
    </>
  );
}

type Send = (path: string, body: object | undefined, success: string) => Promise<boolean>;

function SetupForm({ lobby, disabled, send }: { lobby: Lobby; disabled: boolean; send: Send }) {
  const [title, setTitle] = useState("");
  const [price, setPrice] = useState(10);
  const [count, setCount] = useState(10);
  const [limit, setLimit] = useState(5);
  const [structure, setStructure] = useState("100");

  const pool = price * count;
  const percents = parsePercents(structure);
  const validPrizes = percents.length <= Math.min(10, count)
    && percents.every((percent) => Number.isInteger(percent) && percent > 0)
    && percents.reduce((total, percent) => total + percent, 0) === 100;
  const preset = Object.values(presets).includes(structure) ? structure : "custom";

  async function submit(event: FormEvent) {
    event.preventDefault();
    const created = await send("/api/lottery", {
      title, ticketPrice: price, ticketCount: count, maxTicketsPerUser: limit,
      prizePercents: percents, disclaimerVersion: lobby.disclaimerVersion,
    }, "Lottery created.");
    if (created) setTitle("");
  }

  const numberField = (label: string, value: number, change: (value: number) => void, min: number, max: number) => (
    <label className="mt-4 block text-sm">
      {label}
      <input className="field mt-2" type="number" required min={min} max={max} step={1} value={value || ""}
        onChange={(event) => change(Number(event.target.value))} />
    </label>
  );

  return (
    <form className="panel p-6" onSubmit={(event) => void submit(event)}>
      <p className="eyebrow">Setup</p>
      <h2 className="mt-2 text-lg font-semibold">Start a lottery</h2>
      <label className="mt-4 block text-sm">
        Title
        <input className="field mt-2" required maxLength={80} value={title} onChange={(event) => setTitle(event.target.value)} />
      </label>
      {numberField("Ticket price (credits)", price, setPrice, 1, lobby.maxPool)}
      {numberField("Number of tickets", count, setCount, 2, 1000)}
      {numberField("Maximum tickets per player", limit, setLimit, 1, count)}
      <label className="mt-4 block text-sm">
        Prize structure
        <select className="field mt-2" value={preset}
          onChange={(event) => setStructure(event.target.value === "custom" ? "50,25,15,10" : event.target.value)}>
          {Object.entries(presets).map(([label, value]) => <option key={value} value={value}>{label}</option>)}
          <option value="custom">Custom</option>
        </select>
      </label>
      <label className="mt-4 block text-sm">
        Percent for each place, comma separated
        <input className="field mt-2" required value={structure} onChange={(event) => setStructure(event.target.value)} />
      </label>
      <p className="mt-3 text-sm text-slate-400">
        Pool: {pool} of {lobby.maxPool} credits maximum.
        {validPrizes && ` Prizes before commission: ${prizeAmounts(pool, percents).join(", ")}.`}
      </p>
      {!validPrizes && <p className="mt-2 text-sm text-red-300">Use up to 10 whole percentages totalling 100, no more prizes than tickets.</p>}
      <button className="button-primary mt-4 w-full" disabled={disabled || !validPrizes || pool > lobby.maxPool}>Create lottery</button>
    </form>
  );
}

function LotteryCard({ lottery, version, accepted, busy, send }:
  { lottery: Lottery; version: string; accepted: boolean; busy: boolean; send: Send }) {
  const remaining = lottery.ticketCount - lottery.ticketsSold;
  const allowed = Math.min(remaining, lottery.maxTicketsPerUser - lottery.myTickets.length);
  const [quantity, setQuantity] = useState(1);
  const [check, setCheck] = useState("");
  // Reused after a failed request so a lost response cannot buy twice.
  const requestId = useRef<string | null>(null);

  async function buy(event: FormEvent) {
    event.preventDefault();
    requestId.current ??= crypto.randomUUID();
    const bought = await send(`/api/lottery/${lottery.id}/tickets`,
      { requestId: requestId.current, quantity, disclaimerVersion: version }, "Tickets bought.");
    if (bought) requestId.current = null;
  }

  async function verify() {
    try {
      const result = await recomputeDraw(lottery.seed!, lottery.id, lottery.ticketCount, lottery.prizePercents.length);
      const matches = result.seedHash === lottery.seedHash
        && result.winners.join() === lottery.winners.map((winner) => winner.ticketNumber).join();
      setCheck(matches ? "Verified: the seed and winning tickets match." : "Mismatch: report this draw to support.");
    } catch {
      setCheck("This browser could not check the draw.");
    }
  }

  return (
    <article className="panel p-5" aria-label={lottery.title}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="wrap-anywhere font-semibold">{lottery.title}</h3>
        <p className="text-xs text-accent">{lottery.status}</p>
      </div>
      <p className="mt-2 text-sm text-slate-300">
        Pool {lottery.pool} · ticket {lottery.ticketPrice} · {lottery.ticketsSold}/{lottery.ticketCount} sold · up to {lottery.maxTicketsPerUser} per player
      </p>
      <progress className="mt-2 h-2 w-full" max={lottery.ticketCount} value={lottery.ticketsSold} aria-label="Tickets sold" />
      <p className="mt-2 text-sm text-slate-400">
        Prizes {places(lottery.prizePercents)} · commission {commissionText(lottery.commissionBasisPoints, lottery.commissionFlatFee)} of each prize
      </p>
      {lottery.myTickets.length > 0 && <p className="wrap-anywhere mt-2 text-sm">Your tickets: {lottery.myTickets.join(", ")}</p>}

      {lottery.winners.length > 0 && (
        <ul className="mt-3 space-y-1 text-sm">
          {lottery.winners.map((winner) => (
            <li key={winner.place}>
              #{winner.place}: ticket {winner.ticketNumber}{winner.isMine && " (yours)"} won {winner.prize}, less {winner.commission} commission = {winner.prize - winner.commission}
            </li>
          ))}
        </ul>
      )}

      {lottery.status === "Open" && (
        <form className="mt-3 flex flex-wrap items-end gap-3" onSubmit={(event) => void buy(event)}>
          <label className="text-sm">
            Tickets
            <input className="field mt-1 !w-24" type="number" required min={1} max={Math.max(allowed, 1)} value={quantity || ""}
              onChange={(event) => { setQuantity(Number(event.target.value)); requestId.current = null; }} />
          </label>
          <button className="button-primary" disabled={!accepted || busy || allowed < 1}>
            Buy for {lottery.ticketPrice * quantity}
          </button>
          {lottery.canCancel && (
            <button type="button" className="button-secondary" disabled={busy}
              onClick={() => {
                if (window.confirm(`Cancel "${lottery.title}" and refund all tickets?`))
                  void send(`/api/lottery/${lottery.id}/cancel`, undefined, "Lottery cancelled and tickets refunded.");
              }}>
              Cancel and refund
            </button>
          )}
        </form>
      )}

      <p className="wrap-anywhere mt-3 text-xs text-slate-500">
        Seed hash: {lottery.seedHash}
        {lottery.seed && <><br />Seed: {lottery.seed}</>}
      </p>
      {lottery.seed && <button className="button-secondary mt-2" onClick={() => void verify()}>Verify draw</button>}
      {check && <p className="mt-2 text-sm" role="status">{check}</p>}
    </article>
  );
}
