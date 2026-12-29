import type { ReactNode } from "react";

export function Modal({
  title,
  onClose,
  children,
}: {
  title: string;
  onClose: () => void;
  children: ReactNode;
}) {
  return (
    <div className="fixed inset-0 z-10 grid place-items-center overflow-y-auto bg-black/75 p-4 backdrop-blur-sm" role="presentation">
      <section
        aria-labelledby="modal-title"
        aria-modal="true"
        className="panel my-auto w-full max-w-lg p-6 sm:p-8"
        role="dialog"
      >
        <div className="mb-5 flex items-center justify-between">
          <h2 className="text-xl font-semibold" id="modal-title">{title}</h2>
          <button aria-label="Close dialog" className="grid h-10 w-10 place-items-center rounded-lg text-slate-400 transition hover:bg-white/5 hover:text-[var(--text-strong)]" onClick={onClose}>✕</button>
        </div>
        {children}
      </section>
    </div>
  );
}
