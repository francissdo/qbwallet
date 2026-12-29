import { useAppConfig } from "../appConfig";

export function Brand() {
  const { appName } = useAppConfig().settings;
  return (
    <span className="brand">
      <span className="brand-mark" aria-hidden="true">
        <svg viewBox="0 0 32 32" fill="none">
          <path d="M8 16a8 8 0 1 1 13.7 5.6M24 16a8 8 0 0 1-13.7 5.6" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" />
          <path d="m17 18 5 5" stroke="currentColor" strokeWidth="2.5" strokeLinecap="round" />
        </svg>
      </span>
      <span className="brand-name">{appName === "QBWallet" ? <>QB<span>Wallet</span></> : appName}</span>
    </span>
  );
}
