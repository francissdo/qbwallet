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
    <div className="fixed inset-0 z-10 grid place-items-center bg-black/70 p-4" role="presentation">
      <section
        aria-labelledby="modal-title"
        aria-modal="true"
        className="panel w-full max-w-lg p-6"
        role="dialog"
      >
        <div className="mb-5 flex items-center justify-between">
          <h2 className="text-xl font-semibold" id="modal-title">{title}</h2>
          <button aria-label="Close dialog" className="text-slate-400 hover:text-white" onClick={onClose}>✕</button>
        </div>
        {children}
      </section>
    </div>
  );
}
