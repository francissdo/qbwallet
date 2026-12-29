import { useEffect, useState } from "react";
import axios from "axios";
import { useNavigate } from "react-router-dom";
import { api } from "../api/client";
import { useAuth } from "../auth/AuthContext";
import { Modal } from "../components/Modal";

type Wallet = {
  id: string;
  publicAddress: string;
  network: string;
  algorithmId: string;
  keyVersion: number;
};

export function WalletDashboard() {
  const { setToken } = useAuth();
  const navigate = useNavigate();
  const [wallets, setWallets] = useState<Wallet[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [modal, setModal] = useState<"send" | "receive" | null>(null);
  const [algorithm, setAlgorithm] = useState("AES-256-GCM");
  const [selectedWalletId, setSelectedWalletId] = useState("");
  const [rotating, setRotating] = useState(false);
  const [securityMessage, setSecurityMessage] = useState("");

  useEffect(() => {
    let active = true;
    api.get<Wallet[]>("/api/wallet")
      .then(({ data }) => {
        if (active) {
          setWallets(data);
          setSelectedWalletId(data[0]?.id ?? "");
        }
      })
      .catch((requestError: unknown) => {
        if (!active) return;
        if (axios.isAxiosError(requestError))
          setError(requestError.response?.status === 429 ? "Please wait before retrying." : "Wallet data could not be loaded.");
        else setError("Wallet data could not be loaded.");
      })
      .finally(() => { if (active) setLoading(false); });
    return () => { active = false; };
  }, []);

  function signOut() {
    setToken(null);
    navigate("/login", { replace: true });
  }

  async function rotateEncryption() {
    if (!selectedWalletId || !window.confirm("Re-encrypt this wallet's seed and increment its key version?")) return;
    setSecurityMessage("");
    setRotating(true);
    try {
      const { data } = await api.post<{ algorithmId: string; keyVersion: number }>(
        `/api/wallet/${selectedWalletId}/security/encryption`,
        { targetAlgorithmId: algorithm },
      );
      setWallets((current) => current.map((wallet) =>
        wallet.id === selectedWalletId
          ? { ...wallet, algorithmId: data.algorithmId, keyVersion: data.keyVersion }
          : wallet,
      ));
      setSecurityMessage(`Encryption updated to ${data.algorithmId} (key version ${data.keyVersion}).`);
    } catch (requestError) {
      if (axios.isAxiosError(requestError) && requestError.response?.status === 409)
        setSecurityMessage("The wallet changed concurrently. Refresh and retry.");
      else if (axios.isAxiosError(requestError) && requestError.response?.status === 404)
        setSecurityMessage("Wallet not found.");
      else
        setSecurityMessage("Encryption upgrade failed. The stored wallet data was not changed.");
    } finally {
      setRotating(false);
    }
  }

  return (
    <main className="mx-auto min-h-screen max-w-6xl px-5 py-8 sm:px-8">
      <header className="flex items-center justify-between">
        <div>
          <p className="text-xs font-semibold uppercase tracking-[0.3em] text-accent">QBWallet</p>
          <h1 className="mt-2 text-2xl font-semibold">Wallet overview</h1>
        </div>
        <button className="button-secondary" onClick={signOut}>Sign out</button>
      </header>

      <section className="panel mt-8 flex flex-col justify-between gap-5 p-6 sm:flex-row sm:items-end">
        <div>
          <p className="text-sm text-slate-400">Total balance</p>
          <p className="mt-2 text-3xl font-semibold">— <span className="text-base text-slate-400">BTC</span></p>
          <p className="mt-2 text-xs text-slate-500">A Bitcoin node and balance indexer are not connected.</p>
        </div>
        <div className="flex gap-3">
          <button className="button-primary" onClick={() => setModal("send")}>Send</button>
          <button className="button-secondary" onClick={() => setModal("receive")}>Receive</button>
        </div>
      </section>

      <section className="mt-8 grid gap-6 lg:grid-cols-[1.4fr_1fr]">
        <div className="panel p-6">
          <h2 className="text-lg font-semibold">Bitcoin wallets</h2>
          {loading && <p className="mt-5 text-slate-400">Loading wallets…</p>}
          {error && <p className="mt-5 text-sm text-red-300" role="alert">{error}</p>}
          {!loading && !error && wallets.length === 0 && (
            <p className="mt-5 rounded-lg border border-dashed border-slate-700 p-5 text-sm leading-6 text-slate-400">
              No wallets yet. Wallet creation is intentionally not enabled until key generation, backup/recovery, and custody controls are configured.
            </p>
          )}
          {wallets.map((wallet) => (
            <article className="mt-4 rounded-lg bg-ink p-4" key={wallet.id}>
              <p className="font-medium">{wallet.network}</p>
              <p className="mt-2 break-all font-mono text-xs text-slate-400">{wallet.publicAddress}</p>
              <p className="mt-3 text-xs text-accent">{wallet.algorithmId} · key version {wallet.keyVersion}</p>
            </article>
          ))}
        </div>

        <aside className="panel p-6">
          <p className="text-xs font-semibold uppercase tracking-[0.2em] text-accent">Security</p>
          <h2 className="mt-3 text-lg font-semibold">Upgrade encryption</h2>
          <p className="mt-2 text-sm leading-6 text-slate-400">
            Algorithm migrations must decrypt and re-encrypt the same seed under an audited, versioned key. No migration runs from this placeholder.
          </p>
          <label className="mt-5 block text-sm" htmlFor="algorithm">Target algorithm</label>
          <select className="field mt-2" id="algorithm" onChange={(event) => setAlgorithm(event.target.value)} value={algorithm}>
            <option>AES-256-GCM</option>
            <option>CHACHA20-POLY1305</option>
            <option>VAULT-TRANSIT</option>
          </select>
          <label className="mt-4 block text-sm" htmlFor="wallet-to-upgrade">Wallet</label>
          <select
            className="field mt-2"
            disabled={wallets.length === 0}
            id="wallet-to-upgrade"
            onChange={(event) => setSelectedWalletId(event.target.value)}
            value={selectedWalletId}
          >
            {wallets.map((wallet) => <option key={wallet.id} value={wallet.id}>{wallet.network} · {wallet.publicAddress.slice(0, 12)}…</option>)}
          </select>
          <button className="button-secondary mt-4 w-full disabled:cursor-not-allowed disabled:opacity-50" disabled={rotating || wallets.length === 0} onClick={rotateEncryption}>
            {rotating ? "Re-encrypting…" : "Upgrade protection"}
          </button>
          {securityMessage && <p className="mt-3 text-sm text-slate-300" role="status">{securityMessage}</p>}
        </aside>
      </section>

      {modal === "send" && (
        <Modal onClose={() => setModal(null)} title="Send Bitcoin">
          <p className="text-sm leading-6 text-slate-400">
            Transaction construction, fee selection, signing, and broadcast are not implemented. No funds can be sent from this starter.
          </p>
          <button className="button-secondary mt-5 w-full" onClick={() => setModal(null)}>Close</button>
        </Modal>
      )}
      {modal === "receive" && (
        <Modal onClose={() => setModal(null)} title="Receive Bitcoin">
          <p className="text-sm leading-6 text-slate-400">
            A receive address will appear here after secure wallet creation is configured. Do not send funds to this starter.
          </p>
          <button className="button-secondary mt-5 w-full" onClick={() => setModal(null)}>Close</button>
        </Modal>
      )}
    </main>
  );
}
