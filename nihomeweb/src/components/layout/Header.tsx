import { useRef, useState, useEffect, useMemo } from "react";
import { Link, NavLink, useLocation } from "react-router-dom";
import { Menu, X, User, LogOut, LayoutDashboard } from "lucide-react";
import { cn } from "@/lib/utils";
import { isAdminRole } from "@/lib/auth";
import { useI18n } from "@/lib/i18n";
import { useAppSelector, useAppDispatch } from "@/store";
import { logoutThunk } from "@/store/authSlice";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import LanguageToggle from "@/components/LanguageToggle";
import logoNicon from "@/assets/logo-nicon.png";

const Header = () => {
  const { t } = useI18n();
  const dispatch = useAppDispatch();
  const authUser = useAppSelector((s) => s.auth.user);
  const isAdmin = authUser ? isAdminRole(authUser.role) : false;
  const nav = useMemo(
    () => [
      { to: "/", label: t("site.nav.home") },
      { to: "/profile", label: t("site.nav.profile") },
      { to: "/services", label: t("site.nav.services") },
      { to: "/projects", label: t("site.nav.projects") },
      { to: "/news", label: t("site.nav.news") },
      { to: "/activities", label: t("site.nav.activities") },
      { to: "/clients", label: t("site.nav.clients") },
      { to: "/recruitment", label: t("site.nav.recruitment") },
      { to: "/contact", label: t("site.nav.contact") },
    ],
    [t],
  );
  const [scrolled, setScrolled] = useState(false);
  const [open, setOpen] = useState(false);
  const toggle = useRef<HTMLButtonElement>(null);
  const location = useLocation();

  useEffect(() => {
    const onScroll = () => setScrolled(window.scrollY > 20);
    onScroll();
    window.addEventListener("scroll", onScroll);
    return () => window.removeEventListener("scroll", onScroll);
  }, []);

  useEffect(() => setOpen(false), [location.pathname]);

  const isHome = location.pathname === "/";
  const transparent = isHome && !scrolled && !open;

  return (
    <header
      onKeyDown={(event) => {
        if (open && event.key === "Escape") {
          setOpen(false);
          toggle.current?.focus();
        }
      }}
      className={cn(
        "fixed top-0 left-0 right-0 z-50 transition-colors duration-150",
        transparent ? "bg-transparent" : "bg-background border-b border-border",
      )}
    >
      <div className="container-custom">
        <div className="flex items-center justify-between gap-3 h-20 lg:h-[88px]">
          {/* Logo */}
          <Link to="/" className="flex items-center group shrink-0">
            <img
              src={logoNicon}
              alt="NICON - Partner of Development"
              className={cn(
                "h-10 2xl:h-14 w-auto object-contain transition-colors duration-150",
                transparent && "brightness-0 invert",
              )}
            />
          </Link>

          <nav className="hidden xl:flex items-center gap-1 min-w-0">
            {nav.map((item) => (
              <NavLink
                key={item.to}
                to={item.to}
                end={item.to === "/"}
                className={({ isActive }) =>
                  cn(
                    "px-2 py-3 text-sm font-semibold border-b-2 transition-colors whitespace-nowrap",
                    isActive
                      ? transparent
                        ? "text-white border-white"
                        : "text-primary border-primary"
                      : transparent
                        ? "border-transparent text-white hover:border-white/60"
                        : "border-transparent text-muted-foreground hover:text-foreground",
                  )
                }
              >
                {item.label}
              </NavLink>
            ))}
          </nav>

          {/* Right utilities */}
          <div className="hidden xl:flex items-center gap-2 shrink-0">
            <LanguageToggle variant={transparent ? "dark" : "light"} />
            {authUser ? (
              <DropdownMenu>
                <DropdownMenuTrigger
                  className={cn(
                    "flex items-center gap-1.5 pl-2.5 pr-3 2xl:pl-3 2xl:pr-4 py-2 rounded-lg text-[11px] 2xl:text-xs uppercase tracking-wider font-bold transition-all whitespace-nowrap outline-none focus-visible:ring-2 focus-visible:ring-primary",
                    transparent
                      ? "bg-card text-foreground hover:bg-muted"
                      : "bg-foreground text-background hover:bg-primary",
                  )}
                >
                  <User className="w-3.5 h-3.5" />
                  {isAdmin ? "Admin" : authUser.fullName}
                </DropdownMenuTrigger>
                <DropdownMenuContent align="end" className="w-56">
                  <DropdownMenuLabel className="font-normal">
                    <div className="flex flex-col gap-0.5">
                      <span className="text-sm font-semibold truncate">{authUser.fullName}</span>
                      {authUser.email && (
                        <span className="text-xs text-muted-foreground truncate">
                          {authUser.email}
                        </span>
                      )}
                    </div>
                  </DropdownMenuLabel>
                  <DropdownMenuSeparator />
                  {isAdmin ? (
                    <DropdownMenuItem asChild>
                      <Link to="/admin" className="cursor-pointer">
                        <LayoutDashboard className="w-4 h-4 mr-2" />
                        {t("profile.adminDashboard") || "Trang quản trị"}
                      </Link>
                    </DropdownMenuItem>
                  ) : (
                    <DropdownMenuItem asChild>
                      <Link to="/my-profile" className="cursor-pointer">
                        <User className="w-4 h-4 mr-2" />
                        {t("profile.myProfile") || "Hồ sơ của tôi"}
                      </Link>
                    </DropdownMenuItem>
                  )}
                  <DropdownMenuSeparator />
                  <DropdownMenuItem
                    onSelect={() => {
                      void dispatch(logoutThunk());
                    }}
                    className="cursor-pointer text-destructive focus:text-destructive"
                  >
                    <LogOut className="w-4 h-4 mr-2" />
                    {t("profile.logout") || "Đăng xuất"}
                  </DropdownMenuItem>
                </DropdownMenuContent>
              </DropdownMenu>
            ) : (
              <Link
                to="/login"
                className={cn(
                  "px-3 2xl:px-5 py-2 rounded-lg text-[11px] 2xl:text-xs uppercase tracking-wider font-bold transition-all whitespace-nowrap",
                  transparent
                    ? "bg-card text-foreground hover:bg-muted"
                    : "btn-gradient text-white",
                )}
              >
                {t("site.nav.login")}
              </Link>
            )}
          </div>

          {/* Mobile toggle */}
          <button
            ref={toggle}
            aria-controls="site-menu"
            aria-expanded={open}
            onClick={() => setOpen(!open)}
            className={cn(
              "xl:hidden w-11 h-11 rounded-lg flex items-center justify-center transition-colors",
              transparent ? "bg-card/10 text-white" : "bg-secondary text-foreground",
            )}
            aria-label="Menu"
          >
            {open ? <X className="w-5 h-5" /> : <Menu className="w-5 h-5" />}
          </button>
        </div>
      </div>

      {/* Mobile menu */}
      <div
        id="site-menu"
        hidden={!open}
        className="xl:hidden max-h-[calc(100dvh-5rem)] lg:max-h-[calc(100dvh-5.5rem)] overflow-y-auto overscroll-contain bg-background border-y border-border"
      >
        <nav className="container-custom py-6 flex flex-col gap-1">
          {nav.map((item) => (
            <NavLink
              key={item.to}
              onClick={() => setOpen(false)}
              to={item.to}
              end={item.to === "/"}
              className={({ isActive }) =>
                cn(
                  "px-4 py-3 rounded-xl text-base font-semibold transition-colors",
                  isActive
                    ? "bg-primary text-primary-foreground"
                    : "text-foreground/80 hover:bg-secondary",
                )
              }
            >
              {item.label}
            </NavLink>
          ))}
          <div className="pt-3 mt-2 border-t border-border flex items-center justify-between gap-3">
            <LanguageToggle />
            {authUser ? (
              <div className="flex items-center gap-2">
                <Link
                  to={isAdmin ? "/admin" : "/my-profile"}
                  className="flex items-center gap-1.5 px-4 py-2 rounded-lg text-xs uppercase tracking-wider font-bold whitespace-nowrap bg-foreground text-background hover:bg-primary transition-all"
                >
                  <User className="w-3.5 h-3.5" />
                  {isAdmin ? "Admin" : authUser.fullName}
                </Link>
                <button
                  type="button"
                  onClick={() => {
                    setOpen(false);
                    void dispatch(logoutThunk());
                  }}
                  aria-label={t("profile.logout") || "Đăng xuất"}
                  className="w-11 h-11 rounded-lg flex items-center justify-center bg-secondary text-foreground hover:bg-destructive hover:text-destructive-foreground transition-colors"
                >
                  <LogOut className="w-4 h-4" />
                </button>
              </div>
            ) : (
              <Link
                to="/login"
                className="px-5 py-2 rounded-lg text-xs uppercase tracking-wider font-bold whitespace-nowrap btn-gradient text-white"
              >
                {t("site.nav.login")}
              </Link>
            )}
          </div>
        </nav>
      </div>
    </header>
  );
};

export default Header;
