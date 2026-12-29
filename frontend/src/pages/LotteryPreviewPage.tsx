import { useState } from "react";
import { AppHeader } from "../components/AppHeader";

const ticketCost = 10;
const startingCredits = 100;
const matchingCredits = 160;
const choices = Array.from({ length: 16 }, (_, index) => index + 1);

type DrawResult = { picked: number; drawn: number };

export function LotteryPreviewPage() {
  const [picked, setPicked] = useState(1);
  const [credits, setCredits] = useState(startingCredits);
  const [result, setResult] = useState<DrawResult | null>(null);
  const [error, setError] = useState("");

  function simulateDraw() {
    if (credits < ticketCost || !Number.isInteger(picked) || picked < 1 || picked > 16) {
      setError("Choose a valid number and ensure you have enough practice credits.");
      setResult(null);
      return;
    }

    let drawn: number;
    try {
      drawn = (window.crypto.getRandomValues(new Uint32Array(1))[0] & 15) + 1;
    } catch {
      setError("The simulation could not draw a number. No practice credits were used.");
      setResult(null);
      return;
    }

    setCredits((current) => current - ticketCost + (picked === drawn ? matchingCredits : 0));
    setResult({ picked, drawn });
    setError("");
  }

  return (
    <>
    <AppHeader />
    <main className="page-shell">
      <div>
        <p className="eyebrow">Practice only</p>
        <h1 className="page-title mt-2">Lottery simulation</h1>
        <p className="page-description mt-2">Explore how a drawing works with practice credits.</p>
      </div>
      <p className="notice mt-6">
        Preview only: no money or cryptocurrency is accepted or awarded. This is a private browser simulation,
        not a real lottery or a shared drawing. Nothing is saved or sent to the server.
      </p>

      <section className="panel mt-6 max-w-2xl p-6 sm:p-8">
        <p className="eyebrow">A private simulation</p>
        <h2 className="mt-2 text-lg font-semibold">Practice drawing</h2>
        <p className="mt-2 text-sm text-slate-400">
          Pick one number from 1 to 16. A match earns {matchingCredits} practice credits; each simulated ticket
          costs {ticketCost}. The chance of a match is 1 in 16.
        </p>
        <p className="mt-2 text-sm text-slate-400">
          Practice credits have no cash or crypto value. Refreshing or leaving this page resets the simulation.
          Browser-side draws are not suitable for real gambling.
        </p>

        <p className="mt-6 rounded-xl border border-slate-700/40 bg-ink p-4 font-semibold">Practice credits: {credits}</p>
        <label className="mt-5 block text-sm" htmlFor="lottery-number">Your number</label>
        <select
          className="field mt-2"
          id="lottery-number"
          value={picked}
          onChange={(event) => setPicked(Number(event.target.value))}
        >
          {choices.map((number) => <option key={number} value={number}>{number}</option>)}
        </select>

        <div className="mt-5 flex flex-wrap gap-3">
          <button className="button-primary disabled:opacity-50" disabled={credits < ticketCost} onClick={simulateDraw}>
            Simulate ticket and draw
          </button>
          <button className="button-secondary disabled:opacity-50" disabled>Buy real ticket unavailable</button>
        </div>
        {credits < ticketCost && <p className="mt-3 text-sm text-slate-400">Not enough practice credits to simulate another ticket.</p>}
        {error && <p className="mt-4 text-sm text-red-300" role="alert">{error}</p>}
        {result && (
          <p className="mt-4 text-sm" role="status">
            You picked {result.picked}; the simulated draw was {result.drawn}.{" "}
            {result.picked === result.drawn ? `Match: +${matchingCredits} practice credits.` : "No match."}
            {" "}No cryptocurrency was awarded.
          </p>
        )}
      </section>
    </main>
    </>
  );
}
