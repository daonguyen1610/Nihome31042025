import { useState, useEffect } from "react";
import { Link, useNavigate } from "react-router-dom";
import { ArrowRight } from "lucide-react";
import AuthLayout from "@/components/auth/AuthLayout";
import { Input } from "@/components/ui/input";
import { useToast } from "@/hooks/use-toast";
import { useI18n, translateError } from "@/lib/i18n";
import { isAdminRole } from "@/lib/auth";
import { useAppDispatch, useAppSelector } from "@/store";
import { loginThunk, clearError } from "@/store/authSlice";

const Login = () => {
  const navigate = useNavigate();
  const dispatch = useAppDispatch();
  const { toast } = useToast();
  const { t } = useI18n();
  const { user, loading, error } = useAppSelector((s) => s.auth);
  const [identifier, setIdentifier] = useState("");
  const [password, setPassword] = useState("");

  useEffect(() => {
    if (user) {
      toast({
        title: t("auth.login.toast.title"),
        description: `${t("auth.login.toast.hello")} ${user.fullName}`,
      });
      navigate(isAdminRole(user.role) ? "/admin" : "/profile");
    }
  }, [user, navigate, toast, t]);

  useEffect(() => {
    if (error) {
      toast({
        title: t("auth.error"),
        description: translateError(t, error),
        variant: "destructive",
      });
      dispatch(clearError());
    }
  }, [error, toast, t, dispatch]);

  const submit = (e: React.FormEvent) => {
    e.preventDefault();
    dispatch(loginThunk({ identifier, password }));
  };

  return (
    <AuthLayout>
      <h1 className="font-display text-3xl md:text-4xl font-bold mb-4 tracking-tight">
        {t("auth.login.titleA")} <span className="text-foreground">{t("auth.login.titleB")}</span>
      </h1>
      <p className="text-muted-foreground text-sm mb-8">{t("auth.login.desc")}</p>

      <form onSubmit={submit} className="space-y-4">
        <label className="grid gap-2 text-sm font-medium">
          {t("auth.phoneWithEmail")}
          <Input
            required
            type="text"
            autoComplete="username"
            value={identifier}
            onChange={(e) => setIdentifier(e.target.value)}
            className="h-11 font-normal md:text-sm"
          />
        </label>
        <label className="grid gap-2 text-sm font-medium">
          {t("auth.password")}
          <Input
            required
            type="password"
            autoComplete="current-password"
            value={password}
            onChange={(e) => setPassword(e.target.value)}
            className="h-11 font-normal md:text-sm"
          />
        </label>
        <button
          type="submit"
          disabled={loading}
          className="btn-pill btn-gradient text-white w-full py-3.5 text-sm disabled:opacity-60"
        >
          {loading ? (
            t("auth.processing")
          ) : (
            <>
              {t("auth.login.btn")} <ArrowRight className="w-4 h-4" />
            </>
          )}
        </button>
      </form>

      <div className="text-center mt-4">
        <Link to="/forgot-password" className="text-sm text-primary link-underline">
          {t("auth.login.forgot")}
        </Link>
      </div>
    </AuthLayout>
  );
};

export default Login;
