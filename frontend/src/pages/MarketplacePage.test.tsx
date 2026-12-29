// @vitest-environment jsdom
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MarketplacePage } from "./MarketplacePage";

const mocks = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), delete: vi.fn(), setToken: vi.fn() }));
vi.mock("../api/client", () => ({ api: mocks }));
vi.mock("../auth/AuthContext", () => ({ useAuth: () => ({ setToken: mocks.setToken }) }));

const product = {
  id: "product-1", storeId: "store-1", storeName: "Example store", name: "Example item",
  description: "Test listing", priceCents: 1250, stock: 2, revision: "revision-1", hasAttachment: false, attachmentName: null,
};

function renderMarketplace() {
  return render(<MemoryRouter initialEntries={["/marketplace"]}><MarketplacePage /></MemoryRouter>);
}

describe("marketplace preview", () => {
  beforeEach(() => {
    Object.values(mocks).forEach((mock) => mock.mockReset());
    mocks.get.mockImplementation((path: string) => {
      if (path === "/api/marketplace/products") return Promise.resolve({ data: { items: [product], hasMore: false } });
      if (path === "/api/marketplace/store") return Promise.reject({ isAxiosError: true, response: { status: 404 } });
      if (path === "/api/marketplace/store/products") return Promise.resolve({ data: { items: [], hasMore: false } });
      return Promise.reject(new Error("Unexpected request"));
    });
  });

  afterEach(() => {
    cleanup();
    vi.restoreAllMocks();
  });

  it("offers shared navigation and sign out", async () => {
    const user = userEvent.setup();
    renderMarketplace();
    expect(screen.getByRole("navigation", { name: "Main navigation" })).toBeTruthy();
    expect(screen.getByRole("link", { name: "Marketplace" }).getAttribute("aria-current")).toBe("page");
    await user.click(screen.getByRole("button", { name: "Sign out" }));
    expect(mocks.setToken).toHaveBeenCalledWith(null);
  });

  it("calculates a session cart and limits quantity to available stock", async () => {
    const user = userEvent.setup();
    renderMarketplace();
    const add = await screen.findByRole("button", { name: "Add to cart" });
    await user.click(add);
    await user.click(add);
    await user.click(add);
    expect(screen.getByText("Estimated total: $25.00 USD")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Increase Example item" })).toHaveProperty("disabled", true);
    expect(screen.getByRole("button", { name: "Checkout unavailable" })).toHaveProperty("disabled", true);
    await user.click(screen.getByRole("button", { name: "Decrease Example item" }));
    expect(screen.getByText("Estimated total: $12.50 USD")).toBeTruthy();
    await user.click(screen.getByRole("button", { name: "Remove" }));
    expect(screen.getByText("Your cart is empty.")).toBeTruthy();
  });

  it("creates a store and submits priced inventory in integer cents", async () => {
    const user = userEvent.setup();
    mocks.post.mockImplementation((path: string) => {
      if (path === "/api/marketplace/store")
        return Promise.resolve({ data: { id: "store-1", name: "My store", description: "" } });
      if (path === "/api/marketplace/store/products") return Promise.resolve({ data: product });
      return Promise.reject(new Error("Unexpected request"));
    });
    renderMarketplace();
    await user.type(await screen.findByLabelText("Store name"), "My store");
    await user.click(screen.getByRole("button", { name: "Create store" }));
    await user.type(await screen.findByLabelText("Product name"), "New listing");
    await user.type(screen.getByLabelText("Price (USD)"), "12.34");
    await user.clear(screen.getByLabelText("Stock"));
    await user.type(screen.getByLabelText("Stock"), "3");
    await user.click(screen.getByRole("button", { name: "Add product" }));

    expect(await screen.findByText("Product added.")).toBeTruthy();
    expect(mocks.post).toHaveBeenCalledWith("/api/marketplace/store/products",
      { name: "New listing", description: "", priceCents: 1234, stock: 3 });
  });

  it("reports inventory conflicts instead of silently overwriting", async () => {
    const user = userEvent.setup();
    mocks.get.mockImplementation((path: string) => {
      if (path === "/api/marketplace/store") return Promise.resolve({ data: { id: "store-1", name: "Example store", description: "" } });
      return Promise.resolve({ data: { items: [product], hasMore: false } });
    });
    mocks.put.mockRejectedValue({ isAxiosError: true, response: { status: 409 } });
    renderMarketplace();
    await user.click(await screen.findByRole("button", { name: "Edit" }));
    await user.click(screen.getByRole("button", { name: "Save changes" }));
    expect(await screen.findByText("Product changed elsewhere. Refresh inventory and select it again.")).toBeTruthy();
    expect(mocks.put).toHaveBeenCalledWith("/api/marketplace/store/products/product-1",
      { name: product.name, description: product.description, priceCents: 1250, stock: 2, revision: product.revision });
  });

  it("uploads a private file using the current product revision", async () => {
    const user = userEvent.setup();
    mocks.get.mockImplementation((path: string) => {
      if (path === "/api/marketplace/store") return Promise.resolve({ data: { id: "store-1", name: "Example store", description: "" } });
      return Promise.resolve({ data: { items: [product], hasMore: false } });
    });
    mocks.put.mockResolvedValue({ data: { ...product, hasAttachment: true } });
    renderMarketplace();
    const input = await screen.findByLabelText("Upload private file for Example item");
    const file = new File(["test"], "sample.bin", { type: "application/octet-stream" });
    await user.upload(input, file);

    expect(await screen.findByText("Private file uploaded.")).toBeTruthy();
    const [path, body, config] = mocks.put.mock.calls[0];
    expect(path).toBe("/api/marketplace/store/products/product-1/attachment");
    expect((body as FormData).get("file")).toBe(file);
    expect(config.params.revision).toBe(product.revision);
    expect(config.headers["Content-Type"]).toBeUndefined();
  });

  it("rejects oversized files before uploading", async () => {
    const user = userEvent.setup();
    mocks.get.mockImplementation((path: string) => {
      if (path === "/api/marketplace/store") return Promise.resolve({ data: { id: "store-1", name: "Example store", description: "" } });
      return Promise.resolve({ data: { items: [product], hasMore: false } });
    });
    renderMarketplace();
    const input = await screen.findByLabelText("Upload private file for Example item");
    await user.upload(input, new File([new Uint8Array(2_000_001)], "large.bin"));

    expect(await screen.findByText("Choose a nonempty file no larger than 2,000,000 bytes.")).toBeTruthy();
    expect(mocks.put).not.toHaveBeenCalled();
  });

  it("shows a manual conversion estimate without offering an exchange", async () => {
    const user = userEvent.setup();
    renderMarketplace();
    const section = screen.getByRole("heading", { name: "Manual BTC conversion estimate" }).parentElement!;
    await user.type(within(section).getByLabelText("Bitcoin amount"), "0.00000001");
    await user.type(within(section).getByLabelText("USD per BTC"), "500000");
    expect(within(section).getByRole("status").textContent).toBe("Estimate: $0.01 USD");
    expect(within(section).getByText(/not a live quote/)).toBeTruthy();
    await user.clear(within(section).getByLabelText("Bitcoin amount"));
    await user.type(within(section).getByLabelText("Bitcoin amount"), "21000001");
    expect(within(section).getByRole("alert")).toBeTruthy();
  });
});
