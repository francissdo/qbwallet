import { Navigate } from "react-router-dom";
import { useAuth } from "../auth/AuthContext";

export function AuthCallbackPage() {
  const { token } = useAuth();
  return token ? <Navigate to="/mfa" replace /> : <Navigate to="/login" replace />;
}
