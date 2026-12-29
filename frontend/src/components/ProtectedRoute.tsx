import { Navigate, Outlet } from "react-router-dom";
import { useAuth } from "../auth/AuthContext";

export function ProtectedRoute({ requireMfa = false }: { requireMfa?: boolean }) {
  const { token, mfaComplete } = useAuth();
  if (!token) return <Navigate to="/login" replace />;
  if (requireMfa && !mfaComplete) return <Navigate to="/mfa" replace />;
  if (!requireMfa && mfaComplete && window.location.pathname === "/mfa")
    return <Navigate to="/wallet" replace />;
  return <Outlet />;
}
