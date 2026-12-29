import { Navigate, Route, Routes } from "react-router-dom";
import { useAuth } from "./auth/AuthContext";
import { ProtectedRoute } from "./components/ProtectedRoute";
import { AuthCallbackPage } from "./pages/AuthCallbackPage";
import { LoginPage } from "./pages/LoginPage";
import { MfaPage } from "./pages/MfaPage";
import { WalletDashboard } from "./pages/WalletDashboard";
import { MarketplacePage } from "./pages/MarketplacePage";
import { LotteryPreviewPage } from "./pages/LotteryPreviewPage";

export function App() {
  const { token, mfaComplete } = useAuth();
  return (
    <Routes>
      <Route path="/login" element={token ? <Navigate to={mfaComplete ? "/wallet" : "/mfa"} replace /> : <LoginPage />} />
      <Route path="/auth/callback" element={<AuthCallbackPage />} />
      <Route element={<ProtectedRoute />}>
        <Route path="/mfa" element={<MfaPage />} />
      </Route>
      <Route element={<ProtectedRoute requireMfa />}>
        <Route path="/wallet" element={<WalletDashboard />} />
        <Route path="/marketplace" element={<MarketplacePage />} />
        <Route path="/lottery" element={<LotteryPreviewPage />} />
      </Route>
      <Route path="*" element={<Navigate to={token ? (mfaComplete ? "/wallet" : "/mfa") : "/login"} replace />} />
    </Routes>
  );
}
