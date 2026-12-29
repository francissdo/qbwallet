import { api } from "../api/client";
import { Brand } from "../components/Brand";

const apiBase = api.defaults.baseURL ?? "";

export function LoginPage() {
  return (
    <main className="auth-page">
      <div className="auth-layout">
        <section className="auth-intro">
          <Brand />
          <p className="eyebrow mt-8">A workspace for exploration</p>
          <h1 className="mt-4 max-w-lg text-4xl font-semibold leading-tight tracking-tight sm:text-5xl">
            A clearer view of your digital wallet.
          </h1>
          <p className="mt-5 max-w-md text-base leading-7 text-slate-400">
            Explore your test wallet, marketplace and more in one considered space.
          </p>
          <div className="auth-feature mt-10">
            <p className="text-sm font-semibold text-slate-200">Built for testing, not real funds</p>
            <p className="mt-2 text-sm leading-6 text-slate-400">
              This preview does not move funds. Never use real wallet seed material in a development environment.
            </p>
          </div>
        </section>
        <section className="auth-card" aria-labelledby="sign-in-title">
          <p className="eyebrow">Welcome to QBWallet</p>
          <h2 className="mt-3 text-2xl font-semibold tracking-tight" id="sign-in-title">Sign in to continue</h2>
          <p className="mt-3 text-sm leading-6 text-slate-400">
            Choose an identity provider. Multi-factor authentication is required before wallet access.
          </p>
          <div className="mt-7 grid gap-3">
            <a className="button-primary" href={`${apiBase}/api/auth/external/google`}>Continue with Google</a>
            <a className="button-secondary" href={`${apiBase}/api/auth/external/facebook`}>Continue with Facebook</a>
          </div>
          <p className="mt-7 border-t border-slate-700/50 pt-5 text-xs leading-5 text-slate-400">
            Test environment &middot; No real funds. Never use a real wallet recovery phrase.
          </p>
        </section>
      </div>
    </main>
  );
}
