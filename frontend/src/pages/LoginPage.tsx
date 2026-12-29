import { api } from "../api/client";

const apiBase = api.defaults.baseURL ?? "";

export function LoginPage() {
  return (
    <main className="mx-auto flex min-h-screen max-w-xl flex-col justify-center px-6">
      <p className="mb-3 text-sm font-semibold uppercase tracking-[0.3em] text-accent">QuantumBitWallet</p>
      <h1 className="text-4xl font-semibold">Your keys, protected by design.</h1>
      <p className="mt-4 leading-7 text-slate-400">
        Sign in with an external identity provider. Multi-factor authentication is required before wallet access.
      </p>
      <div className="mt-8 grid gap-3">
        <a className="button-primary text-center" href={`${apiBase}/api/auth/external/google`}>Continue with Google</a>
        <a className="button-secondary text-center" href={`${apiBase}/api/auth/external/facebook`}>Continue with Facebook</a>
      </div>
      <p className="mt-6 text-xs leading-5 text-slate-500">
        This foundation does not custody or move funds yet. Never use real wallet seed material in a development environment.
      </p>
    </main>
  );
}
