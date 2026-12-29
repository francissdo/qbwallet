// @vitest-environment jsdom
import { act, cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { App } from "../../App";
import { AppConfigProvider } from "../../appConfig";

const auth = vi.hoisted(() => ({ token: "t" as string | null, mfaComplete: true, setToken: vi.fn() }));
const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn(), defaults: {} }));
vi.mock("../../auth/AuthContext", () => ({ useAuth: () => auth }));
vi.mock("../../api/client", () => ({ api: mocks, isOffline: () => false }));
vi.mock("../WalletDashboard", () => ({ WalletDashboard: () => <h1>Wallet page</h1> }));

let isAdmin = true;
const settings = {
  appName: "Acme Coin", theme: "light", accentColor: "#112233", announcement: "Maintenance tonight",
  marketplaceEnabled: true, lotteryEnabled: false, registrationOpen: true,
};
const lotteries = [{ id: "l1", title: "Pool", status: "Open", ticketPrice: 10, ticketsSold: 1, ticketCount: 4, createdAtUtc: "2026-01-01T00:00:00Z" }];

beforeEach(() => {
  mocks.get.mockImplementation(async (path: string) => ({
    data: path === "/api/app-settings" ? settings
      : path === "/api/me" ? { isAdmin }
        : path === "/api/admin/lotteries" ? lotteries
          : { users: 3, salesCents: 0, salesCommissionCents: 0 },
  }));
  mocks.post.mockResolvedValue({ data: {} });
});
afterEach(() => { cleanup(); vi.resetAllMocks(); isAdmin = true; });

const renderAdmin = () => render(
  <MemoryRouter initialEntries={["/admin"]}><AppConfigProvider><App /></AppConfigProvider></MemoryRouter>);

it("sends non-administrators back to the wallet", async () => {
  isAdmin = false;
  renderAdmin();

  expect(await screen.findByRole("heading", { name: "Wallet page" })).toBeTruthy();
});

it("shows an offline screen until the API is back", async () => {
  const user = userEvent.setup();
  renderAdmin();
  await screen.findByRole("tab", { name: "Lotteries" });

  act(() => { window.dispatchEvent(new Event("qbwallet:offline")); });
  expect(screen.getByRole("heading", { name: "Acme Coin is offline" })).toBeTruthy();
  await user.click(screen.getByRole("button", { name: "Try again" }));

  expect(await screen.findByRole("tab", { name: "Lotteries" })).toBeTruthy();
  expect(screen.queryByRole("heading", { name: "Acme Coin is offline" })).toBeNull();
});

it("keeps the saved mail password unless a new one is typed", async () => {
  const loaded = mocks.get.getMockImplementation()!;
  mocks.get.mockImplementation(async (path: string) => {
    if (path === "/api/admin/logs/status") return { data: { databaseAvailable: true, vaultAvailable: true, waitingFiles: 0, waitingBytes: 0 } };
    if (path.startsWith("/api/admin/logs?")) return { data: { items: [], hasMore: false } };
    if (path === "/api/admin/logs/settings") return {
      data: {
        version: 3, hasPassword: true, levels: ["Information"], securityModes: ["StartTls"],
        settings: {
          minimumLevel: "Information", frameworkLevel: "Information", slowRequestMs: 3000, retentionDays: 30,
          maxSpoolMegabytes: 200, databaseCheckSeconds: 15, alertRecipients: [],
          smtp: { host: "", port: 587, security: "StartTls", username: "", from: "", password: "" },
        },
      },
    };
    return loaded(path);
  });
  mocks.put.mockResolvedValue({ data: {} });
  const user = userEvent.setup();
  renderAdmin();

  await user.click(await screen.findByRole("tab", { name: "Logs" }));
  await user.type(await screen.findByLabelText("Other recipients (comma separated)"), "a@example.test; b@example.test");
  await user.click(screen.getByRole("button", { name: "Save logging settings" }));
  await user.type(screen.getByLabelText("Reason for this change"), "Add alerts");
  await user.click(screen.getByRole("button", { name: "Confirm change" }));

  expect(mocks.put).toHaveBeenCalledWith("/api/admin/logs/settings", expect.objectContaining({
    password: null, version: 3, reason: "Add alerts",
    settings: expect.objectContaining({ alertRecipients: ["a@example.test", "b@example.test"] }),
  }));
});

it("applies the configured theme and requires a reason before changing anything", async () => {
  const user = userEvent.setup();
  renderAdmin();

  await user.click(await screen.findByRole("tab", { name: "Lotteries" }));
  expect(document.documentElement.dataset.theme).toBe("light");
  expect(document.documentElement.style.getPropertyValue("--color-accent")).toBe("#112233");
  expect(screen.getByText("Maintenance tonight")).toBeTruthy();
  expect(screen.queryByRole("link", { name: "Lottery" })).toBeNull();

  await user.click(await screen.findByRole("button", { name: "Cancel and refund" }));
  expect(mocks.post).not.toHaveBeenCalled();
  await user.type(screen.getByLabelText("Reason for this change"), "Duplicate pool");
  await user.click(screen.getByRole("button", { name: "Confirm change" }));

  expect(mocks.post).toHaveBeenCalledWith("/api/admin/lotteries/l1/cancel", { reason: "Duplicate pool" });
});
