import { useState } from "react";

function parseUnits(value: string, decimals: number, wholeDigits: number): bigint | null {
  const pattern = new RegExp(`^(\\d{1,${wholeDigits}})(?:\\.(\\d{1,${decimals}}))?$`);
  const match = pattern.exec(value.trim());
  if (!match) return null;
  return BigInt(match[1]) * 10n ** BigInt(decimals) + BigInt((match[2] ?? "").padEnd(decimals, "0"));
}

export function ManualConversion() {
  const [bitcoin, setBitcoin] = useState("");
  const [rate, setRate] = useState("");
  const satoshis = parseUnits(bitcoin, 8, 8);
  const rateCents = parseUnits(rate, 2, 9);
  const valid = satoshis !== null && satoshis <= 2_100_000_000_000_000n && rateCents !== null && rateCents > 0n;
  const cents = valid ? (satoshis * rateCents + 50_000_000n) / 100_000_000n : null;

  return (
    <section className="panel mt-5 p-6 sm:p-8">
      <p className="eyebrow">Calculator</p>
      <h2 className="mt-2 text-lg font-semibold">Manual BTC conversion estimate</h2>
      <p className="mt-2 text-sm text-slate-400">Enter your own USD per BTC rate. This is not a live quote and cannot execute an exchange.</p>
      <div className="mt-4 grid gap-4 sm:grid-cols-2">
        <div><label className="block text-sm" htmlFor="estimate-btc">Bitcoin amount</label><input className="field mt-2" id="estimate-btc" inputMode="decimal" onChange={(event) => setBitcoin(event.target.value)} placeholder="0.00000000" value={bitcoin} /></div>
        <div><label className="block text-sm" htmlFor="estimate-rate">USD per BTC</label><input className="field mt-2" id="estimate-rate" inputMode="decimal" onChange={(event) => setRate(event.target.value)} placeholder="0.00" value={rate} /></div>
      </div>
      {cents !== null && <p className="mt-4 font-medium" role="status">Estimate: ${(cents / 100n).toLocaleString("en-US")}.{String(cents % 100n).padStart(2, "0")} USD</p>}
      {bitcoin && rate && !valid && <p className="mt-4 text-sm text-red-300" role="alert">Enter up to 21 million BTC with at most eight decimals and a positive USD rate with at most two decimals.</p>}
    </section>
  );
}
