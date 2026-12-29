import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
  type ReactNode,
} from "react";
import { getAccessToken, readTokenClaims, setAccessToken } from "./token";

type AuthContextValue = {
  token: string | null;
  mfaComplete: boolean;
  setToken: (token: string | null) => void;
};

const AuthContext = createContext<AuthContextValue | null>(null);

function tokenFromCallback(): string | null {
  const params = new URLSearchParams(window.location.hash.slice(1));
  const token = params.get("pending");
  if (token) window.history.replaceState(null, document.title, window.location.pathname);
  return token;
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const [token, updateToken] = useState<string | null>(() => {
    // StrictMode runs this twice and the first run clears the URL, so keep the stored token.
    const callbackToken = tokenFromCallback() ?? getAccessToken();
    setAccessToken(callbackToken);
    return callbackToken;
  });

  const setToken = useCallback((nextToken: string | null) => {
    setAccessToken(nextToken);
    updateToken(nextToken);
  }, []);

  useEffect(() => {
    const handleUnauthorized = () => setToken(null);
    window.addEventListener("qbwallet:unauthorized", handleUnauthorized);
    return () => window.removeEventListener("qbwallet:unauthorized", handleUnauthorized);
  }, [setToken]);

  const mfaComplete = useMemo(() => {
    if (!token) return false;
    try {
      return readTokenClaims(token).amr === "mfa";
    } catch {
      setAccessToken(null);
      return false;
    }
  }, [token]);

  return (
    <AuthContext.Provider value={{ token: token ?? getAccessToken(), mfaComplete, setToken }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth(): AuthContextValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error("useAuth must be used within AuthProvider.");
  return value;
}
