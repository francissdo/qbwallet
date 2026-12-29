// @vitest-environment jsdom
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "../App";
import { recomputeDraw } from "../lotteryDraw";
import { LotteryPage, type Lobby, type Lottery } from "./LotteryPage";

const auth = vi.hoisted(() => ({ token: null as string | null, mfaComplete: false, setToken: vi.fn() }));
const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn() }));
vi.mock("../auth/AuthContext", () => ({ useAuth: () => auth }));
vi.mock("../api/client", () => ({ api: mocks }));
vi.mock("./LoginPage", () => ({ LoginPage: () => <h1>Sign in</h1> }));
vi.mock("./MfaPage", () => ({ MfaPage: () => <h1>Complete MFA</h1> }));

const open: Lottery = {
  id: "lot-1", title: "Friday pool", status: "Open", ticketPrice: 10, ticketCount: 4, ticketsSold: 1,
  maxTicketsPerUser: 2, pool: 40, prizePercents: [75, 25], commissionBasisPoints: 1000, commissionFlatFee: 0,
  seedHash: "abc", seed: null, myTickets: [], winners: [], canCancel: false,
};
const lobby: Lobby = {
  balance: 1000, maxPool: 500, commissionBasisPoints: 1000, commissionFlatFee: 0,
  disclaimerVersion: "v1", disclaimer: ["Practice credits only."], lotteries: [open],
};

describe("pooled lottery", () => {
  beforeEach(() => {
    mocks.get.mockResolvedValue({ data: lobby });
    mocks.post.mockResolvedValue({ data: {} });
  });
  afterEach(() => {
    cleanup();
    vi.resetAllMocks();
    auth.token = null;
    auth.mfaComplete = false;
  });

  it("only opens through the authenticated MFA route", async () => {
    const renderRoute = () => render(<MemoryRouter initialEntries={["/lottery"]}><App /></MemoryRouter>);
    const unauthenticated = renderRoute();
    expect(screen.getByRole("heading", { name: "Sign in" })).toBeTruthy();
    unauthenticated.unmount();

    auth.token = "pending";
    const pending = renderRoute();
    expect(screen.getByRole("heading", { name: "Complete MFA" })).toBeTruthy();
    pending.unmount();

    auth.mfaComplete = true;
    renderRoute();
    expect(await screen.findByRole("heading", { name: "Pooled lottery" })).toBeTruthy();
  });

  it("shows the disclaimer and requires acceptance before buying or creating", async () => {
    const user = userEvent.setup();
    render(<MemoryRouter><LotteryPage /></MemoryRouter>);

    expect(await screen.findByText("Practice credits only.")).toBeTruthy();
    expect(screen.getByText("Current platform commission: 10% from each prize.")).toBeTruthy();
    const card = within(screen.getByRole("article", { name: "Friday pool" }));
    const buy = card.getByRole("button", { name: "Buy for 10" });
    expect(buy).toHaveProperty("disabled", true);
    expect(screen.getByRole("button", { name: "Create lottery" })).toHaveProperty("disabled", true);

    await user.click(screen.getByRole("checkbox"));
    await user.click(buy);
    expect(mocks.post).toHaveBeenCalledWith("/api/lottery/lot-1/tickets",
      expect.objectContaining({ quantity: 1, disclaimerVersion: "v1" }));
    expect(await screen.findByText("Tickets bought.")).toBeTruthy();
  });

  it("sends the configured prize structure and blocks invalid totals", async () => {
    const user = userEvent.setup();
    render(<MemoryRouter><LotteryPage /></MemoryRouter>);
    await user.click(await screen.findByRole("checkbox"));
    await user.type(screen.getByLabelText("Title"), "Team pool");
    await user.selectOptions(screen.getByLabelText("Prize structure"), "60,30,10");
    expect(screen.getByText(/Prizes before commission: 60, 30, 10\./)).toBeTruthy();

    const percents = screen.getByLabelText("Percent for each place, comma separated");
    await user.clear(percents);
    await user.type(percents, "60,30");
    expect(screen.getByRole("button", { name: "Create lottery" })).toHaveProperty("disabled", true);

    await user.type(percents, ",10");
    await user.click(screen.getByRole("button", { name: "Create lottery" }));
    expect(mocks.post).toHaveBeenCalledWith("/api/lottery", {
      title: "Team pool", ticketPrice: 10, ticketCount: 10, maxTicketsPerUser: 5,
      prizePercents: [60, 30, 10], disclaimerVersion: "v1",
    });
  });

  it("recomputes the same winners as the server", async () => {
    // Same vector as LotteryApiTests.cs, computed independently.
    const result = await recomputeDraw("a".repeat(64), "11111111-2222-3333-4444-555555555555", 10, 3);
    expect(result.seedHash).toBe("e0e77a507412b120f6ede61f62295b1a7b2ff19d3dcc8f7253e51663470c888e");
    expect(result.winners).toEqual([7, 4, 5]);
  });
});
