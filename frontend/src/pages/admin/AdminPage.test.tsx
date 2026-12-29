// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { App } from "../../App";
import { AppConfigProvider } from "../../appConfig";

const auth = vi.hoisted(() => ({ token: "t" as string | null, mfaComplete: true, setToken: vi.fn() }));
const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn(), defaults: {} }));
vi.mock("../../auth/AuthContext", () => ({ useAuth: () => auth }));
vi.mock("../../api/client", () => ({ api: mocks }));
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
