import { Link, NavLink, useNavigate } from "react-router-dom";
import { useAuth } from "../auth/AuthContext";
import { Brand } from "./Brand";

export function AppHeader() {
  const { setToken } = useAuth();
  const navigate = useNavigate();
  const navClass = ({ isActive }: { isActive: boolean }) => isActive ? "nav-link nav-link-active" : "nav-link";

  function signOut() {
    setToken(null);
    navigate("/login", { replace: true });
  }

  return (
    <header className="app-bar">
      <div className="app-bar-inner">
        <Link className="brand-link" to="/wallet" aria-label="QBWallet home"><Brand /></Link>
        <nav className="app-nav" aria-label="Main navigation">
          <NavLink className={navClass} to="/wallet">Wallet</NavLink>
          <NavLink className={navClass} to="/marketplace">Marketplace</NavLink>
          <NavLink className={navClass} to="/lottery">Lottery</NavLink>
        </nav>
        <button className="sign-out" onClick={signOut}>Sign out</button>
      </div>
    </header>
  );
}
