import { useEffect, useRef, useState, type FormEvent } from "react";
import axios from "axios";
import { api } from "../api/client";
import { AppHeader } from "../components/AppHeader";
import { ManualConversion } from "../components/ManualConversion";
import { OrdersPanel } from "../components/OrdersPanel";
import { dollars } from "../format";

type Store = { id: string; name: string; description: string };
type Product = {
  id: string;
  storeId: string;
  storeName: string;
  name: string;
  description: string;
  priceCents: number;
  stock: number;
  revision: string;
  hasAttachment: boolean;
  attachmentName: string | null;
};
type Page = { items: Product[]; hasMore: boolean };
type CartItem = { product: Product; quantity: number };
type ProductForm = { name: string; description: string; price: string; stock: string };

const emptyForm: ProductForm = { name: "", description: "", price: "", stock: "0" };
const pageSize = 50;

function priceInCents(value: string): number | null {
  const match = /^(\d{1,7})(?:\.(\d{1,2}))?$/.exec(value.trim());
  if (!match) return null;
  const cents = Number(match[1]) * 100 + Number((match[2] ?? "").padEnd(2, "0"));
  return cents >= 1 && cents <= 999_999_999 ? cents : null;
}

export function MarketplacePage() {
  const [catalog, setCatalog] = useState<Page | null>(null);
  const [catalogOffset, setCatalogOffset] = useState(0);
  const [catalogVersion, setCatalogVersion] = useState(0);
  const [catalogError, setCatalogError] = useState("");
  const [catalogLoading, setCatalogLoading] = useState(true);
  const [store, setStore] = useState<Store | null>(null);
  const [storeLoading, setStoreLoading] = useState(true);
  const [storeError, setStoreError] = useState("");
  const [storeLoadFailed, setStoreLoadFailed] = useState(false);
  const [storeName, setStoreName] = useState("");
  const [storeDescription, setStoreDescription] = useState("");
  const [inventory, setInventory] = useState<Page | null>(null);
  const [inventoryOffset, setInventoryOffset] = useState(0);
  const [inventoryVersion, setInventoryVersion] = useState(0);
  const [inventoryError, setInventoryError] = useState("");
  const [inventoryLoading, setInventoryLoading] = useState(false);
  const [form, setForm] = useState<ProductForm>(emptyForm);
  const [editing, setEditing] = useState<Product | null>(null);
  const [saving, setSaving] = useState(false);
  const [actionMessage, setActionMessage] = useState("");
  const [cart, setCart] = useState<CartItem[]>([]);
  const [ordering, setOrdering] = useState(false);
  const [orderMessage, setOrderMessage] = useState("");
  const [orderVersion, setOrderVersion] = useState(0);
  // Reused when retrying an unchanged cart so a lost response cannot create a second order.
  const requestId = useRef<string | null>(null);

  useEffect(() => { requestId.current = null; }, [cart]);

  useEffect(() => {
    let active = true;
    setCatalogLoading(true);
    setCatalogError("");
    api.get<Page>("/api/marketplace/products", { params: { skip: catalogOffset } })
      .then(({ data }) => { if (active) setCatalog(data); })
      .catch(() => { if (active) setCatalogError("Products could not be loaded."); })
      .finally(() => { if (active) setCatalogLoading(false); });
    return () => { active = false; };
  }, [catalogOffset, catalogVersion]);

  useEffect(() => {
    let active = true;
    api.get<Store>("/api/marketplace/store")
      .then(({ data }) => { if (active) setStore(data); })
      .catch((error: unknown) => {
        if (active && !(axios.isAxiosError(error) && error.response?.status === 404)) {
          setStoreLoadFailed(true);
          setStoreError("Your store could not be loaded.");
        }
      })
      .finally(() => { if (active) setStoreLoading(false); });
    return () => { active = false; };
  }, []);

  useEffect(() => {
    if (!store) return;
    let active = true;
    setInventoryLoading(true);
    setInventoryError("");
    api.get<Page>("/api/marketplace/store/products", { params: { skip: inventoryOffset } })
      .then(({ data }) => { if (active) setInventory(data); })
      .catch(() => { if (active) setInventoryError("Inventory could not be loaded."); })
      .finally(() => { if (active) setInventoryLoading(false); });
    return () => { active = false; };
  }, [store, inventoryOffset, inventoryVersion]);

  async function createStore(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setStoreError("");
    setSaving(true);
    try {
      const { data } = await api.post<Store>("/api/marketplace/store", { name: storeName, description: storeDescription });
      setStore(data);
      setStoreName("");
      setStoreDescription("");
    } catch (error) {
      setStoreError(axios.isAxiosError(error) && error.response?.status === 409
        ? "A store already exists for this account. Refresh the page."
        : "Store creation failed. Check the name and try again.");
    } finally {
      setSaving(false);
    }
  }

  function refreshProducts() {
    setInventoryVersion((value) => value + 1);
    setCatalogVersion((value) => value + 1);
  }

  async function saveProduct(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setActionMessage("");
    const priceCents = priceInCents(form.price);
    if (priceCents === null || !/^\d{1,7}$/.test(form.stock) || Number(form.stock) > 1_000_000 || !form.name.trim()) {
      setActionMessage("Enter a name, a price from $0.01 to $9,999,999.99, and a whole stock quantity up to 1,000,000.");
      return;
    }
    const details = { name: form.name, description: form.description, priceCents, stock: Number(form.stock) };
    setSaving(true);
    try {
      if (editing)
        await api.put(`/api/marketplace/store/products/${editing.id}`, { ...details, revision: editing.revision });
      else
        await api.post("/api/marketplace/store/products", details);
      setForm(emptyForm);
      setEditing(null);
      setActionMessage(editing ? "Product updated." : "Product added.");
      refreshProducts();
    } catch (error) {
      setActionMessage(axios.isAxiosError(error) && error.response?.status === 409
        ? "Product changed elsewhere. Refresh inventory and select it again."
        : "Product could not be saved.");
    } finally {
      setSaving(false);
    }
  }

  async function deleteProduct(product: Product) {
    if (!window.confirm(`Remove "${product.name}" and its private file from your store?`)) return;
    setSaving(true);
    setActionMessage("");
    try {
      await api.delete(`/api/marketplace/store/products/${product.id}`, { params: { revision: product.revision } });
      if (editing?.id === product.id) { setEditing(null); setForm(emptyForm); }
      setActionMessage("Product removed.");
      refreshProducts();
    } catch (error) {
      setActionMessage(axios.isAxiosError(error) && error.response?.status === 409
        ? "Product changed elsewhere. Refresh inventory and retry."
        : "Product could not be removed.");
    } finally {
      setSaving(false);
    }
  }

  async function uploadAttachment(product: Product, file: File) {
    if (file.size === 0 || file.size > 2_000_000) {
      setActionMessage("Choose a nonempty file no larger than 2,000,000 bytes.");
      return;
    }
    const body = new FormData();
    body.append("file", file);
    setSaving(true);
    setActionMessage("");
    try {
      await api.put(`/api/marketplace/store/products/${product.id}/attachment`, body, {
        params: { revision: product.revision },
        headers: { "Content-Type": undefined },
      });
      setActionMessage("Private file uploaded.");
      refreshProducts();
    } catch (error) {
      setActionMessage(axios.isAxiosError(error) && error.response?.status === 409
        ? "Product changed elsewhere. Refresh inventory and retry."
        : "File upload failed. Check its size and try again.");
    } finally {
      setSaving(false);
    }
  }

  async function downloadAttachment(product: Product) {
    setActionMessage("");
    try {
      const { data } = await api.get<Blob>(`/api/marketplace/store/products/${product.id}/attachment`, { responseType: "blob" });
      const url = URL.createObjectURL(data);
      const link = document.createElement("a");
      link.href = url;
      link.download = product.attachmentName?.replace(/[\\/\x00-\x1f\x7f]/g, "_") || `product-${product.id}.bin`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch {
      setActionMessage("Private file could not be downloaded.");
    }
  }

  async function removeAttachment(product: Product) {
    if (!window.confirm(`Remove the private file for "${product.name}"?`)) return;
    setSaving(true);
    setActionMessage("");
    try {
      await api.delete(`/api/marketplace/store/products/${product.id}/attachment`, { params: { revision: product.revision } });
      setActionMessage("Private file removed.");
      refreshProducts();
    } catch (error) {
      setActionMessage(axios.isAxiosError(error) && error.response?.status === 409
        ? "Product changed elsewhere. Refresh inventory and retry."
        : "Private file could not be removed.");
    } finally {
      setSaving(false);
    }
  }

  function refreshOrders() {
    setOrderVersion((value) => value + 1);
    refreshProducts();
  }

  async function placeOrder() {
    setOrdering(true);
    setOrderMessage("");
    requestId.current ??= crypto.randomUUID();
    try {
      await api.post("/api/marketplace/orders", {
        requestId: requestId.current,
        items: cart.map((item) => ({ productId: item.product.id, quantity: item.quantity, expectedPriceCents: item.product.priceCents })),
      });
      setCart([]);
      setOrderMessage("Test order placed. No payment was taken.");
      refreshOrders();
    } catch (error) {
      const reason = axios.isAxiosError<{ error?: string }>(error) ? error.response?.data?.error : undefined;
      setOrderMessage(reason
        ? `${reason} Remove the item and add it again to use current details.`
        : "The order could not be confirmed. Retry; an unchanged cart is not ordered twice.");
      refreshOrders();
    } finally {
      setOrdering(false);
    }
  }

  function addToCart(product: Product) {
    setOrderMessage("");
    setCart((current) => {
      const existing = current.find((item) => item.product.id === product.id);
      if (!existing) return [...current, { product, quantity: 1 }];
      return current.map((item) => item.product.id === product.id
        ? { product, quantity: Math.min(item.quantity + 1, product.stock, 99) }
        : item);
    });
  }

  const cartTotal = cart.reduce((total, item) => total + BigInt(item.product.priceCents) * BigInt(item.quantity), 0n);

  return (
    <>
    <AppHeader />
    <main className="page-shell">
      <div>
        <p className="eyebrow">Explore &amp; create</p>
        <h1 className="page-title mt-2">Marketplace preview</h1>
        <p className="page-description mt-2">Browse listings or manage your own test store.</p>
      </div>
      <p className="notice mt-6">
        Test only: orders update stock and record the platform fee, but no payment is taken and nothing is shipped or delivered.
      </p>

      <div className="mt-6 grid items-start gap-5 md:grid-cols-[1.65fr_1fr]">
        <section className="panel min-w-0 p-6 sm:p-8">
          <div className="flex flex-wrap items-center justify-between gap-4"><div><p className="eyebrow">Discover</p><h2 className="mt-2 text-lg font-semibold">Storefront</h2></div><button className="button-secondary" disabled={catalogLoading} onClick={() => setCatalogVersion((value) => value + 1)}>Refresh</button></div>
          {catalogLoading && <p className="mt-4 text-sm text-slate-400">Loading products…</p>}
          {catalogError && <p className="mt-4 text-sm text-red-300" role="alert">{catalogError}</p>}
          {!catalogLoading && !catalogError && catalog?.items.length === 0 && <p className="mt-4 text-sm text-slate-400">No products on this page.</p>}
          {!catalogLoading && !catalogError && catalog?.items.map((product) => (
            <article className="mt-4 rounded-xl border border-slate-700/40 bg-ink p-5" key={product.id}>
              <p className="wrap-anywhere font-semibold">{product.name}</p>
              <p className="wrap-anywhere mt-1 text-xs text-accent">{product.storeName}</p>
              <p className="mt-2 whitespace-pre-wrap break-words text-sm text-slate-400">{product.description}</p>
              <div className="mt-4 flex flex-wrap items-center justify-between gap-3">
                <p className="text-sm">{dollars(product.priceCents)} USD · {product.stock} in stock</p>
                <button className="button-secondary disabled:opacity-50" disabled={product.stock === 0} onClick={() => addToCart(product)}>Add to cart</button>
              </div>
            </article>
          ))}
          <div className="mt-6 flex flex-wrap gap-2">
            <button className="button-secondary disabled:opacity-50" disabled={catalogLoading || catalogOffset === 0} onClick={() => setCatalogOffset((value) => Math.max(0, value - pageSize))}>Previous products</button>
            <button className="button-secondary disabled:opacity-50" disabled={catalogLoading || !!catalogError || !catalog?.hasMore} onClick={() => setCatalogOffset((value) => value + pageSize)}>Next products</button>
          </div>
        </section>

        <section className="panel min-w-0 p-6 sm:p-8">
          <p className="eyebrow">Your selection</p>
          <h2 className="mt-2 text-lg font-semibold">Shopping cart</h2>
          <p className="mt-2 text-sm text-slate-400">Session only. Prices and stock can change; nothing is reserved.</p>
          {cart.length === 0 && <p className="mt-4 text-sm text-slate-400">Your cart is empty.</p>}
          {cart.map((item) => (
            <article className="mt-4 rounded-lg bg-ink p-4" key={item.product.id}>
              <p className="wrap-anywhere font-medium">{item.product.name}</p>
              <p className="mt-1 text-sm text-slate-400">{dollars(item.product.priceCents)} × {item.quantity}</p>
              <div className="mt-3 flex flex-wrap gap-2">
                <button aria-label={`Decrease ${item.product.name}`} className="button-secondary" onClick={() => setCart((current) => current.flatMap((entry) => entry.product.id !== item.product.id ? [entry] : entry.quantity > 1 ? [{ ...entry, quantity: entry.quantity - 1 }] : []))}>−</button>
                <button aria-label={`Increase ${item.product.name}`} className="button-secondary disabled:opacity-50" disabled={item.quantity >= Math.min(item.product.stock, 99)} onClick={() => addToCart(item.product)}>+</button>
                <button className="button-secondary" onClick={() => setCart((current) => current.filter((entry) => entry.product.id !== item.product.id))}>Remove</button>
              </div>
            </article>
          ))}
          <p className="mt-5 font-semibold">Estimated total: {dollars(cartTotal)} USD</p>
          <button className="button-primary mt-4 w-full disabled:opacity-50" disabled={ordering || cart.length === 0} onClick={() => void placeOrder()}>{ordering ? "Placing order…" : "Place test order (no payment)"}</button>
          {orderMessage && <p className="wrap-anywhere mt-3 text-sm text-slate-300" role="status">{orderMessage}</p>}
        </section>
      </div>

      <OrdersPanel hasStore={store !== null} version={orderVersion} onChanged={refreshOrders} />

      <section className="panel mt-5 p-6 sm:p-8">
        <p className="eyebrow">For sellers</p>
        <h2 className="mt-2 text-lg font-semibold">Your store and inventory</h2>
        {storeLoading && <p className="mt-4 text-sm text-slate-400">Loading store…</p>}
        {storeError && <p className="mt-4 text-sm text-red-300" role="alert">{storeError}</p>}
        {!storeLoading && !store && !storeLoadFailed && (
          <form className="mt-4 space-y-3" onSubmit={createStore}>
            <label className="block text-sm" htmlFor="store-name">Store name</label>
            <input className="field" id="store-name" maxLength={100} onChange={(event) => setStoreName(event.target.value)} required value={storeName} />
            <label className="block text-sm" htmlFor="store-description">Description</label>
            <textarea className="field" id="store-description" maxLength={2000} onChange={(event) => setStoreDescription(event.target.value)} value={storeDescription} />
            <button className="button-primary disabled:opacity-50" disabled={saving} type="submit">{saving ? "Creating…" : "Create store"}</button>
          </form>
        )}
        {store && (
          <>
            <p className="wrap-anywhere mt-3 font-medium">{store.name}</p><p className="mt-1 whitespace-pre-wrap break-words text-sm text-slate-400">{store.description}</p>
            <form className="mt-6 grid gap-3 sm:grid-cols-2" onSubmit={saveProduct}>
              <h3 className="font-semibold sm:col-span-2">{editing ? "Edit product" : "Add product"}</h3>
              <div><label className="block text-sm" htmlFor="product-name">Product name</label><input className="field mt-1" id="product-name" maxLength={120} onChange={(event) => setForm({ ...form, name: event.target.value })} required value={form.name} /></div>
              <div><label className="block text-sm" htmlFor="product-price">Price (USD)</label><input className="field mt-1" id="product-price" inputMode="decimal" onChange={(event) => setForm({ ...form, price: event.target.value })} required value={form.price} /></div>
              <div><label className="block text-sm" htmlFor="product-stock">Stock</label><input className="field mt-1" id="product-stock" inputMode="numeric" onChange={(event) => setForm({ ...form, stock: event.target.value })} required value={form.stock} /></div>
              <div className="sm:col-span-2"><label className="block text-sm" htmlFor="product-description">Description</label><textarea className="field mt-1" id="product-description" maxLength={4000} onChange={(event) => setForm({ ...form, description: event.target.value })} value={form.description} /></div>
              <div className="flex flex-wrap gap-2 sm:col-span-2"><button className="button-primary disabled:opacity-50" disabled={saving} type="submit">{saving ? "Saving…" : editing ? "Save changes" : "Add product"}</button>{editing && <button className="button-secondary" onClick={() => { setEditing(null); setForm(emptyForm); }} type="button">Cancel edit</button>}</div>
            </form>
            {actionMessage && <p className="mt-3 text-sm text-slate-300" role="status">{actionMessage}</p>}
            <div className="mt-6 flex items-center justify-between gap-3"><h3 className="font-semibold">Inventory</h3><button className="button-secondary" disabled={inventoryLoading} onClick={() => setInventoryVersion((value) => value + 1)}>Refresh inventory</button></div>
            <p className="mt-2 text-sm text-slate-400">One private file per product, up to 2,000,000 bytes. Buyers cannot access files; delivery is not implemented.</p>
            {inventoryLoading && <p className="mt-3 text-sm text-slate-400">Loading inventory…</p>}
            {inventoryError && <p className="mt-3 text-sm text-red-300" role="alert">{inventoryError}</p>}
            {!inventoryLoading && !inventoryError && inventory?.items.length === 0 && <p className="mt-3 text-sm text-slate-400">No products on this page.</p>}
            {!inventoryLoading && !inventoryError && inventory?.items.map((product) => (
              <article className="mt-3 flex flex-wrap items-center justify-between gap-3 rounded-lg bg-ink p-4" key={product.id}>
                <div className="min-w-0"><p className="wrap-anywhere font-medium">{product.name}</p><p className="mt-1 text-sm text-slate-400">{dollars(product.priceCents)} USD · {product.stock} in stock</p></div>
                <div className="flex flex-wrap gap-2">
                  <button className="button-secondary" disabled={saving} onClick={() => { setEditing(product); setForm({ name: product.name, description: product.description, price: (product.priceCents / 100).toFixed(2), stock: String(product.stock) }); setActionMessage(""); }}>Edit</button>
                  <label className="button-secondary cursor-pointer">Upload file<input aria-label={`Upload private file for ${product.name}`} className="sr-only" disabled={saving} onChange={(event) => { const file = event.currentTarget.files?.[0]; event.currentTarget.value = ""; if (file) void uploadAttachment(product, file); }} type="file" /></label>
                  {product.hasAttachment && <><button className="button-secondary" onClick={() => void downloadAttachment(product)}>Download private file</button><button className="button-secondary" disabled={saving} onClick={() => void removeAttachment(product)}>Remove private file</button></>}
                  <button className="button-secondary" disabled={saving} onClick={() => void deleteProduct(product)}>Remove</button>
                </div>
              </article>
            ))}
            <div className="mt-4 flex flex-wrap gap-2"><button className="button-secondary disabled:opacity-50" disabled={inventoryLoading || inventoryOffset === 0} onClick={() => setInventoryOffset((value) => Math.max(0, value - pageSize))}>Previous inventory</button><button className="button-secondary disabled:opacity-50" disabled={inventoryLoading || !!inventoryError || !inventory?.hasMore} onClick={() => setInventoryOffset((value) => value + pageSize)}>Next inventory</button></div>
          </>
        )}
      </section>
      <ManualConversion />
    </main>
    </>
  );
}
