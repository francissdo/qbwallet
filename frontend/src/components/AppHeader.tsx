import { Link, NavLink, useLocation, useNavigate } from "react-router-dom";
import { useAppConfig } from "../appConfig";
import { useAuth } from "../auth/AuthContext";
import { Brand } from "./Brand";

export function AppHeader() {
  const { setToken } = useAuth();
  const { settings, isAdmin, suspended } = useAppConfig();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const paused = (pathname === "/marketplace" && !settings.marketplaceEnabled) || (pathname === "/lottery" && !settings.lotteryEnabled);
  const navClass = ({ isActive }: { isActive: boolean }) => isActive ? "nav-link nav-link-active" : "nav-link";

  function signOut() {
    setToken(null);
    navigate("/login", { replace: true });
  }

  return (
    <header className="app-bar">
      <div className="app-bar-inner">
        <Link className="brand-link" to="/wallet" aria-label={`${settings.appName} home`}><Brand /></Link>
        <nav className="app-nav" aria-label="Main navigation">
          <NavLink className={navClass} to="/wallet">Wallet</NavLink>
          {settings.marketplaceEnabled && <NavLink className={navClass} to="/marketplace">Marketplace</NavLink>}
          {settings.lotteryEnabled && <NavLink className={navClass} to="/lottery">Lottery</NavLink>}
          {isAdmin && <NavLink className={navClass} to="/admin">Admin</NavLink>}
        </nav>
        <button className="sign-out" onClick={signOut}>Sign out</button>
      </div>
      <div className="mx-auto grid max-w-7xl gap-2 px-4 sm:px-8 [&:not(:empty)]:pb-3">
        {suspended && <p className="notice" role="alert">Your account is suspended. Contact support.</p>}
        {paused && <p className="notice" role="status">This feature is paused by the administrator. New activity is not accepted.</p>}
        {settings.announcement && <p className="notice" role="status">{settings.announcement}</p>}
      </div>
    </header>
  );
}
