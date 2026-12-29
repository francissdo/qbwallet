// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, describe, expect, it, vi } from "vitest";
import { App } from "../App";
import { LotteryPreviewPage } from "./LotteryPreviewPage";

const auth = vi.hoisted(() => ({ token: null as string | null, mfaComplete: false, setToken: vi.fn() }));
vi.mock("../auth/AuthContext", () => ({ useAuth: () => auth }));
vi.mock("./LoginPage", () => ({ LoginPage: () => <h1>Sign in</h1> }));
vi.mock("./MfaPage", () => ({ MfaPage: () => <h1>Complete MFA</h1> }));

function renderLottery() {
  return render(<MemoryRouter><LotteryPreviewPage /></MemoryRouter>);
}

function setDrawnValue(value: number) {
  return vi.spyOn(window.crypto, "getRandomValues").mockImplementation((array) => {
    if (!(array instanceof Uint32Array)) throw new Error("Unexpected random buffer");
    array[0] = value;
    return array;
  });
}

describe("lottery simulation", () => {
  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
    auth.token = null;
    auth.mfaComplete = false;
  });

  it("only opens the simulation through the authenticated MFA route", () => {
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
    expect(screen.getByRole("heading", { name: "Lottery simulation" })).toBeTruthy();
  });

  it("simulates a matching and a nonmatching ticket without awarding crypto", async () => {
    const user = userEvent.setup();
    const random = setDrawnValue(0);
    renderLottery();

    expect(screen.getByText(/no money or cryptocurrency is accepted or awarded/i)).toBeTruthy();
    expect(screen.getByRole("button", { name: "Buy real ticket unavailable" })).toHaveProperty("disabled", true);
    await user.click(screen.getByRole("button", { name: "Simulate ticket and draw" }));
    expect(screen.getByText("Practice credits: 250")).toBeTruthy();
    expect(screen.getByRole("status").textContent).toContain("Match: +160 practice credits.");
    expect(screen.getByRole("status").textContent).toContain("No cryptocurrency was awarded.");

    random.mockImplementation((array) => {
      if (!(array instanceof Uint32Array)) throw new Error("Unexpected random buffer");
      array[0] = 1;
      return array;
    });
    await user.selectOptions(screen.getByLabelText("Your number"), "3");
    await user.click(screen.getByRole("button", { name: "Simulate ticket and draw" }));
    expect(screen.getByText("Practice credits: 240")).toBeTruthy();
    expect(screen.getByRole("status").textContent).toContain("You picked 3; the simulated draw was 2. No match.");
  });

  it("stops draws without enough credits and resets when the page is reopened", async () => {
    const user = userEvent.setup();
    setDrawnValue(1);
    const page = renderLottery();
    for (let index = 0; index < 10; index++)
      await user.click(screen.getByRole("button", { name: "Simulate ticket and draw" }));

    expect(screen.getByText("Practice credits: 0")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Simulate ticket and draw" })).toHaveProperty("disabled", true);
    page.unmount();
    renderLottery();
    expect(screen.getByText("Practice credits: 100")).toBeTruthy();
    expect(screen.queryByRole("status")).toBeNull();
  });

  it("reports random generator failures without charging practice credits", async () => {
    const user = userEvent.setup();
    vi.spyOn(window.crypto, "getRandomValues").mockImplementation(() => { throw new Error("Unavailable"); });
    renderLottery();
    await user.click(screen.getByRole("button", { name: "Simulate ticket and draw" }));

    expect(screen.getByRole("alert").textContent).toContain("No practice credits were used.");
    expect(screen.getByText("Practice credits: 100")).toBeTruthy();
    expect(screen.queryByRole("status")).toBeNull();
  });
});
