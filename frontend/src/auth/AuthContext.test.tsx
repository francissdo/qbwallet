// @vitest-environment jsdom
import { cleanup, render } from "@testing-library/react";
import { StrictMode } from "react";
import { afterEach, expect, it } from "vitest";
import { AuthProvider } from "./AuthContext";
import { getAccessToken, setAccessToken } from "./token";

afterEach(() => {
  cleanup();
  setAccessToken(null);
});

it("keeps the sign-in callback token when StrictMode initializes twice", () => {
  const token = `header.${btoa(JSON.stringify({ amr: "mfa" }))}.signature`;
  window.history.replaceState(null, "", `/auth/callback#pending=${token}`);
  render(<StrictMode><AuthProvider><p>app</p></AuthProvider></StrictMode>);

  expect(getAccessToken()).toBe(token);
  expect(window.location.hash).toBe("");
});
