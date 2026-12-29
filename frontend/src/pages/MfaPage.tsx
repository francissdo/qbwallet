import { useEffect, useState, type FormEvent } from "react";
import axios from "axios";
import { useNavigate } from "react-router-dom";
import { api } from "../api/client";
import { useAuth } from "../auth/AuthContext";
import { Brand } from "../components/Brand";

type SetupResponse = { sharedKey: string; authenticatorUri: string };
type ApiError = { error?: string; title?: string };

function errorMessage(error: unknown): string {
  if (axios.isAxiosError<ApiError>(error))
    return error.response?.data?.error ?? error.response?.data?.title ?? "The request could not be completed.";
  return "The request could not be completed.";
}

export function MfaPage() {
  const { setToken } = useAuth();
  const navigate = useNavigate();
  const [setup, setSetup] = useState<SetupResponse | null>(null);
  const [code, setCode] = useState("");
  const [error, setError] = useState("");
  const [loadingSetup, setLoadingSetup] = useState(true);
  const [submitting, setSubmitting] = useState(false);

  useEffect(() => {
    let active = true;
    api.get<SetupResponse>("/api/auth/mfa/setup")
      .then(({ data }) => { if (active) setSetup(data); })
      .catch((requestError: unknown) => {
        if (axios.isAxiosError(requestError) && requestError.response?.status === 409) return;
        if (active) setError(errorMessage(requestError));
      })
      .finally(() => { if (active) setLoadingSetup(false); });
    return () => { active = false; };
  }, []);

  async function verify(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError("");
    setSubmitting(true);
    try {
      const { data } = await api.post<{ accessToken: string }>("/api/auth/mfa/verify", { code });
      setToken(data.accessToken);
      navigate("/wallet", { replace: true });
    } catch (requestError) {
      setError(errorMessage(requestError));
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main className="auth-page">
      <div className="mx-auto w-full max-w-xl">
        <Brand />
        <div className="auth-card mt-8">
          <p className="eyebrow">Account security</p>
          <h1 className="mt-3 text-3xl font-semibold tracking-tight">Verify your authenticator</h1>
          <p className="mt-3 leading-7 text-slate-400">
            Wallet endpoints remain unavailable until this step succeeds. Add the account to a TOTP authenticator, then enter its six-digit code.
          </p>
          {loadingSetup && <p className="mt-6 text-slate-400">Preparing MFA setup…</p>}
          {!loadingSetup && setup && (
            <section className="panel mt-6 space-y-3 p-5">
              <h2 className="font-semibold">Set up an authenticator</h2>
              <p className="text-sm text-slate-400">Enter this secret manually in your authenticator app. Keep it private.</p>
              <code className="block break-all rounded-lg bg-ink p-3 text-accent">{setup.sharedKey}</code>
              <details className="text-sm text-slate-400">
                <summary className="cursor-pointer">Show setup URI</summary>
                <code className="mt-2 block break-all">{setup.authenticatorUri}</code>
              </details>
            </section>
          )}
          {!loadingSetup && !setup && !error && (
            <p className="panel mt-6 p-5 text-slate-300">Enter the code from your enrolled authenticator.</p>
          )}
          {error && <p className="mt-5 rounded-lg border border-red-500/40 bg-red-950/40 p-3 text-sm text-red-200" role="alert">{error}</p>}
          <form className="mt-6 space-y-4" onSubmit={verify}>
            <label className="block text-sm font-medium" htmlFor="totp">Authenticator code</label>
            <input
              autoComplete="one-time-code"
              className="field tracking-[0.35em]"
              id="totp"
              inputMode="numeric"
              maxLength={8}
              onChange={(event) => setCode(event.target.value)}
              pattern="[0-9 \-]{6,8}"
              required
              value={code}
            />
            <button className="button-primary w-full disabled:opacity-50" disabled={submitting || loadingSetup} type="submit">
              {submitting ? "Verifying…" : "Verify and continue"}
            </button>
          </form>
        </div>
      </div>
    </main>
  );
}
