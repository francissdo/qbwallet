import { useEffect, useState } from "react";
import axios from "axios";
import { Link, useNavigate } from "react-router-dom";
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

type Transaction = {
  transactionId: string;
  direction: string;
  amountSatoshis: number;
  status: string;
  createdAtUtc: string;
};

type NodeStatus = {
  network: string;
  blocks: number;
  headers: number;
  bestBlockHash: string;
};

function formatBitcoin(satoshis: number): string {
  const sign = satoshis < 0 ? "-" : "";
  const absolute = Math.abs(satoshis);
  return `${sign}${Math.floor(absolute / 100_000_000)}.${String(absolute % 100_000_000).padStart(8, "0")}`;
}

export function WalletDashboard() {
  const { setToken } = useAuth();
  const navigate = useNavigate();
  const [wallets, setWallets] = useState<Wallet[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [modal, setModal] = useState<"send" | "receive" | "create" | "recover" | null>(null);
  const [algorithm, setAlgorithm] = useState("AES-256-GCM");
  const [selectedWalletId, setSelectedWalletId] = useState("");
  const [historyWalletId, setHistoryWalletId] = useState("");
  const [rotating, setRotating] = useState(false);
  const [securityMessage, setSecurityMessage] = useState("");
  const [transactions, setTransactions] = useState<Transaction[]>([]);
  const [transactionsLoading, setTransactionsLoading] = useState(false);
  const [transactionsError, setTransactionsError] = useState("");
  const [nodeStatus, setNodeStatus] = useState<NodeStatus | null>(null);
  const [nodeError, setNodeError] = useState("");
  const [walletSaving, setWalletSaving] = useState(false);
  const [walletActionError, setWalletActionError] = useState("");
  const [recoveryPhrase, setRecoveryPhrase] = useState("");
  const [recoveryInput, setRecoveryInput] = useState("");

  useEffect(() => {
    let active = true;
    api.get<Wallet[]>("/api/wallet")
      .then(({ data }) => {
        if (active) {
          setWallets(data);
          setSelectedWalletId(data[0]?.id ?? "");
          setHistoryWalletId(data[0]?.id ?? "");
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

  useEffect(() => {
    let active = true;
    api.get<NodeStatus>("/api/bitcoin/node")
      .then(({ data }) => { if (active) setNodeStatus(data); })
      .catch(() => { if (active) setNodeError("Regtest node is not configured or is unavailable."); });
    return () => { active = false; };
  }, []);

  useEffect(() => {
    if (!historyWalletId) {
      setTransactions([]);
      setTransactionsLoading(false);
      setTransactionsError("");
      return;
    }

    let active = true;
    setTransactions([]);
    setTransactionsError("");
    setTransactionsLoading(true);
    api.get<Transaction[]>(`/api/wallet/${historyWalletId}/transactions`)
      .then(({ data }) => { if (active) setTransactions(data); })
      .catch(() => { if (active) setTransactionsError("Transaction history could not be loaded."); })
      .finally(() => { if (active) setTransactionsLoading(false); });
    return () => { active = false; };
  }, [historyWalletId]);

  function signOut() {
    setToken(null);
    navigate("/login", { replace: true });
  }

  function closeWalletModal() {
    if (walletSaving) return;
    if (recoveryPhrase && !window.confirm("Have you saved the recovery phrase? It will not be shown again.")) return;
    setRecoveryPhrase("");
    setRecoveryInput("");
    setWalletActionError("");
    setModal(null);
  }

  function addWallet(wallet: Wallet) {
    setWallets((current) => [...current, wallet]);
    setSelectedWalletId((current) => current || wallet.id);
    setHistoryWalletId((current) => current || wallet.id);
  }

  function walletRequestError(requestError: unknown): string {
    if (axios.isAxiosError(requestError)) {
      if (requestError.response?.status === 400) return "The recovery phrase is invalid.";
      if (requestError.response?.status === 409) return "This regtest wallet is already registered.";
      if (requestError.response?.status === 429) return "Please wait before retrying.";
    }
    return "Wallet operation failed. Check the API, database, Vault, and regtest node before retrying.";
  }

  async function createWallet() {
    setWalletActionError("");
    setWalletSaving(true);
    try {
      const { data } = await api.post<{ wallet: Wallet; recoveryPhrase: string }>("/api/wallet/regtest");
      addWallet(data.wallet);
      setRecoveryPhrase(data.recoveryPhrase);
    } catch (requestError) {
      setWalletActionError(walletRequestError(requestError));
    } finally {
      setWalletSaving(false);
    }
  }

  async function recoverWallet() {
    setWalletActionError("");
    setWalletSaving(true);
    try {
      const { data } = await api.post<Wallet>("/api/wallet/regtest/recover", { recoveryPhrase: recoveryInput });
      addWallet(data);
      setRecoveryInput("");
      setModal(null);
    } catch (requestError) {
      setWalletActionError(walletRequestError(requestError));
    } finally {
      setWalletSaving(false);
    }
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
        <div className="flex flex-wrap gap-2"><Link className="button-secondary" to="/marketplace">Marketplace</Link><Link className="button-secondary" to="/lottery">Lottery preview</Link><button className="button-secondary" onClick={signOut}>Sign out</button></div>
      </header>

      <section className="panel mt-8 p-6" aria-label="Bitcoin regtest node">
        <h2 className="text-lg font-semibold">Bitcoin regtest node</h2>
        {!nodeStatus && !nodeError && <p className="mt-2 text-sm text-slate-400">Checking node status…</p>}
        {nodeError && <p className="mt-2 text-sm text-slate-400" role="status">{nodeError}</p>}
        {nodeStatus && (
          <div className="mt-2 text-sm text-slate-400">
            <p>Connected to {nodeStatus.network} · {nodeStatus.blocks} blocks · {nodeStatus.headers} headers</p>
            <p className="mt-2 break-all font-mono text-xs">Best block: {nodeStatus.bestBlockHash}</p>
          </div>
        )}
      </section>

      <section className="panel mt-8 flex flex-col justify-between gap-5 p-6 sm:flex-row sm:items-end">
        <div>
          <p className="text-sm text-slate-400">Total balance</p>
          <p className="mt-2 text-3xl font-semibold">— <span className="text-base text-slate-400">BTC</span></p>
          <p className="mt-2 text-xs text-slate-500">Wallet balance indexing is not configured.</p>
        </div>
        <div className="flex gap-3">
          <button className="button-primary" onClick={() => setModal("send")}>Send</button>
          <button className="button-secondary" onClick={() => setModal("receive")}>Receive</button>
        </div>
      </section>

      <section className="mt-8 grid gap-6 lg:grid-cols-[1.4fr_1fr]">
        <div className="panel p-6">
          <div className="flex flex-wrap items-center justify-between gap-3">
            <h2 className="text-lg font-semibold">Bitcoin wallets</h2>
            <div className="flex gap-2">
              <button className="button-secondary disabled:opacity-50" disabled={!nodeStatus} onClick={() => setModal("recover")}>Recover regtest</button>
              <button className="button-primary disabled:opacity-50" disabled={!nodeStatus} onClick={() => setModal("create")}>Create regtest</button>
            </div>
          </div>
          {loading && <p className="mt-5 text-slate-400">Loading wallets…</p>}
          {error && <p className="mt-5 text-sm text-red-300" role="alert">{error}</p>}
          {!loading && !error && wallets.length === 0 && (
            <p className="mt-5 rounded-lg border border-dashed border-slate-700 p-5 text-sm leading-6 text-slate-400">
              No wallets yet. Connect a regtest node and Vault to create or recover a test wallet.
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
            Re-encrypt the same wallet secret with a versioned key. This starter is not suitable for real funds.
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

      <section className="panel mt-8 p-6">
        <h2 className="text-lg font-semibold">Transaction history</h2>
        <p className="mt-2 text-sm text-slate-400">
          Stored records for the selected wallet. These records are not indexed or verified against the node.
        </p>
        {wallets.length > 0 && (
          <>
            <label className="mt-5 block text-sm" htmlFor="history-wallet">Wallet</label>
            <select className="field mt-2" id="history-wallet" onChange={(event) => setHistoryWalletId(event.target.value)} value={historyWalletId}>
              {wallets.map((wallet) => <option key={wallet.id} value={wallet.id}>{wallet.network} · {wallet.publicAddress.slice(0, 12)}…</option>)}
            </select>
          </>
        )}
        {transactionsLoading && <p className="mt-5 text-sm text-slate-400">Loading transactions…</p>}
        {transactionsError && <p className="mt-5 text-sm text-red-300" role="alert">{transactionsError}</p>}
        {!loading && !error && !historyWalletId && <p className="mt-5 text-sm text-slate-400">No wallet selected.</p>}
        {historyWalletId && !transactionsLoading && !transactionsError && transactions.length === 0 && (
          <p className="mt-5 text-sm text-slate-400">No stored transactions.</p>
        )}
        {transactions.map((transaction, index) => (
          <article className="mt-4 rounded-lg bg-ink p-4" key={`${transaction.transactionId}-${index}`}>
            <div className="flex flex-wrap justify-between gap-2">
              <p className="font-medium">{transaction.direction} · {formatBitcoin(transaction.amountSatoshis)} BTC</p>
              <p className="text-sm text-slate-400">{transaction.status}</p>
            </div>
            <p className="mt-2 break-all font-mono text-xs text-slate-400">{transaction.transactionId}</p>
            <p className="mt-2 text-xs text-slate-500">{new Date(transaction.createdAtUtc).toLocaleString()}</p>
          </article>
        ))}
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
            Regtest addresses accept test coins only. Balances and transaction indexing are not yet available. Never send real funds.
          </p>
          {wallets.filter((wallet) => wallet.network === "bitcoin-regtest").map((wallet) => (
            <p className="mt-4 break-all rounded-lg bg-ink p-3 font-mono text-sm" key={wallet.id}>{wallet.publicAddress}</p>
          ))}
          {!wallets.some((wallet) => wallet.network === "bitcoin-regtest") && (
            <p className="mt-4 text-sm text-slate-400">Create or recover a regtest wallet first.</p>
          )}
          <button className="button-secondary mt-5 w-full" onClick={() => setModal(null)}>Close</button>
        </Modal>
      )}
      {modal === "create" && (
        <Modal onClose={closeWalletModal} title="Create regtest wallet">
          {!recoveryPhrase ? (
            <>
              <p className="text-sm leading-6 text-slate-400">Create a test-only wallet. Save its recovery phrase securely; it will be shown only once. Never use real funds.</p>
              <button className="button-primary mt-5 w-full disabled:opacity-50" disabled={walletSaving} onClick={createWallet}>
                {walletSaving ? "Creating…" : "Create wallet"}
              </button>
            </>
          ) : (
            <>
              <p className="text-sm leading-6 text-slate-400">Save this test-only recovery phrase now. Anyone with it can control the wallet. It will not be shown again.</p>
              <p className="mt-4 break-words rounded-lg bg-ink p-4 font-mono text-sm" data-private>{recoveryPhrase}</p>
              <button className="button-secondary mt-5 w-full" onClick={closeWalletModal}>I have saved the phrase</button>
            </>
          )}
          {walletActionError && <p className="mt-4 text-sm text-red-300" role="alert">{walletActionError}</p>}
        </Modal>
      )}
      {modal === "recover" && (
        <Modal onClose={closeWalletModal} title="Recover regtest wallet">
          <p className="text-sm leading-6 text-slate-400">Enter an English BIP-39 recovery phrase for this test-only wallet. No passphrase is supported.</p>
          <label className="mt-4 block text-sm" htmlFor="recovery-phrase">Recovery phrase</label>
          <textarea
            autoComplete="off"
            className="field mt-2"
            id="recovery-phrase"
            onChange={(event) => setRecoveryInput(event.target.value)}
            rows={4}
            spellCheck={false}
            value={recoveryInput}
          />
          <button className="button-primary mt-5 w-full disabled:opacity-50" disabled={walletSaving || !recoveryInput.trim()} onClick={recoverWallet}>
            {walletSaving ? "Recovering…" : "Recover wallet"}
          </button>
          {walletActionError && <p className="mt-4 text-sm text-red-300" role="alert">{walletActionError}</p>}
        </Modal>
      )}
    </main>
  );
}
