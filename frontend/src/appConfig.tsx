import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import axios from "axios";
import { api } from "./api/client";
import { useAuth } from "./auth/AuthContext";

export type AppSettings = {
  appName: string;
  theme: string;
  accentColor: string | null;
  announcement: string;
  marketplaceEnabled: boolean;
  lotteryEnabled: boolean;
  registrationOpen: boolean;
};

type AppConfig = {
  settings: AppSettings;
  isAdmin: boolean;
  adminChecked: boolean;
  suspended: boolean;
  reload: () => Promise<void>;
};

const defaults: AppSettings = {
  appName: "QBWallet", theme: "midnight", accentColor: null, announcement: "",
  marketplaceEnabled: true, lotteryEnabled: true, registrationOpen: true,
};

const AppConfigContext = createContext<AppConfig>({
  settings: defaults, isAdmin: false, adminChecked: true, suspended: false, reload: async () => {},
});

export function applyTheme(settings: AppSettings) {
  const root = document.documentElement;
  root.dataset.theme = settings.theme;
  // Set as a property value, and only when it is a plain hex colour.
  if (settings.accentColor && /^#[0-9a-f]{6}$/i.test(settings.accentColor))
    root.style.setProperty("--color-accent", settings.accentColor);
  else root.style.removeProperty("--color-accent");
  document.title = settings.appName;
}

export function AppConfigProvider({ children }: { children: ReactNode }) {
  const { token, mfaComplete } = useAuth();
  const [settings, setSettings] = useState(defaults);
  const [me, setMe] = useState<{ token: string; isAdmin: boolean; suspended: boolean } | null>(null);

  const reload = useCallback(async () => {
    try {
      const { data } = await api.get<AppSettings>("/api/app-settings");
      setSettings(data);
      applyTheme(data);
    } catch {
      // The built-in defaults stay in place if the API cannot be reached.
    }
  }, []);

  useEffect(() => { void reload(); }, [reload]);

  useEffect(() => {
    if (!token || !mfaComplete) return;
    let active = true;
    api.get<{ isAdmin: boolean }>("/api/me")
      .then(({ data }) => { if (active) setMe({ token, isAdmin: data.isAdmin, suspended: false }); })
      .catch((error: unknown) => {
        const suspended = axios.isAxiosError(error) && error.response?.status === 403;
        if (active) setMe({ token, isAdmin: false, suspended });
      });
    return () => { active = false; };
  }, [token, mfaComplete]);

  const current = token && me?.token === token ? me : null;
  return (
    <AppConfigContext.Provider
      value={{ settings, isAdmin: current?.isAdmin ?? false, adminChecked: current !== null, suspended: current?.suspended ?? false, reload }}
    >
      {children}
    </AppConfigContext.Provider>
  );
}

export const useAppConfig = () => useContext(AppConfigContext);
