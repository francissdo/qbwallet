// @vitest-environment jsdom
import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { WalletDashboard } from "./WalletDashboard";

const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock("../api/client", () => ({ api: { get: mocks.get, post: mocks.post } }));
vi.mock("../auth/AuthContext", () => ({ useAuth: () => ({ setToken: vi.fn() }) }));

const wallet = {
  id: "wallet-id",
  publicAddress: "bcrt1qexampleaddress",
  network: "bitcoin-regtest",
  algorithmId: "AES-256-GCM",
  keyVersion: 1,
};
const phrase = "test-only recovery phrase";

function renderDashboard() {
  return render(<MemoryRouter><WalletDashboard /></MemoryRouter>);
}

describe("regtest wallet dashboard", () => {
  beforeEach(() => {
    mocks.get.mockReset();
    mocks.post.mockReset();
    mocks.get.mockImplementation((path: string) => {
      if (path === "/api/wallet") return Promise.resolve({ data: [] });
      if (path === "/api/bitcoin/node") return Promise.resolve({ data: { network: "regtest", blocks: 0, headers: 0, bestBlockHash: "hash" } });
      if (path.endsWith("/transactions")) return Promise.resolve({ data: [] });
      return Promise.reject(new Error("Unexpected request"));
    });
  });

  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
  });

  it("creates a test wallet and removes the one-time phrase on close", async () => {
    const user = userEvent.setup();
    mocks.post.mockResolvedValue({ data: { wallet, recoveryPhrase: phrase } });
    vi.spyOn(window, "confirm").mockReturnValue(true);
    renderDashboard();

    await user.click(await screen.findByRole("button", { name: "Create regtest" }));
    await user.click(screen.getByRole("button", { name: "Create wallet" }));
    expect(await screen.findByText(phrase)).toBeTruthy();
    expect(mocks.post).toHaveBeenCalledWith("/api/wallet/regtest");
    await user.click(screen.getByRole("button", { name: "I have saved the phrase" }));

    expect(screen.queryByText(phrase)).toBeNull();
    expect(screen.getByText(wallet.publicAddress)).toBeTruthy();
  });

  it("shows a recovery error and can retry successfully", async () => {
    const user = userEvent.setup();
    mocks.post
      .mockRejectedValueOnce({ isAxiosError: true, response: { status: 400 } })
      .mockResolvedValueOnce({ data: wallet });
    renderDashboard();

    await user.click(await screen.findByRole("button", { name: "Recover regtest" }));
    const dialog = screen.getByRole("dialog");
    await user.type(within(dialog).getByLabelText("Recovery phrase"), phrase);
    await user.click(within(dialog).getByRole("button", { name: "Recover wallet" }));
    expect(await within(dialog).findByRole("alert")).toHaveProperty("textContent", "The recovery phrase is invalid.");
    await user.click(within(dialog).getByRole("button", { name: "Recover wallet" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(mocks.post).toHaveBeenLastCalledWith("/api/wallet/regtest/recover", { recoveryPhrase: phrase });
    expect(screen.getByText(wallet.publicAddress)).toBeTruthy();
  });

  it("disables creation and recovery when the regtest node is unavailable", async () => {
    mocks.get.mockImplementation((path: string) =>
      path === "/api/wallet" ? Promise.resolve({ data: [] }) : Promise.reject(new Error("offline")));
    renderDashboard();

    expect(await screen.findByText("Regtest node is not configured or is unavailable.")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Create regtest" })).toHaveProperty("disabled", true);
    expect(screen.getByRole("button", { name: "Recover regtest" })).toHaveProperty("disabled", true);
  });
});
