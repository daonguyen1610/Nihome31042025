import { useState, useEffect } from "react";
import { Link, useNavigate } from "react-router-dom";
import { ArrowRight } from "lucide-react";
import AuthLayout from "@/components/auth/AuthLayout";
import { Input } from "@/components/ui/input";
import OtpResendButton from "@/components/auth/OtpResendButton";
import { useToast } from "@/hooks/use-toast";
import { useI18n, translateError } from "@/lib/i18n";
import { useAppDispatch, useAppSelector } from "@/store";
import {
  forgotStartThunk,
  forgotVerifyOtpThunk,
  forgotCompleteThunk,
  forgotResetDirectThunk,
  resendForgotOtpThunk,
  clearError,
  clearOtpFlow,
} from "@/store/authSlice";

type Step = "identifier" | "otp" | "newPassword" | "done";

const ForgotPassword = () => {
  const navigate = useNavigate();
  const dispatch = useAppDispatch();
  const { toast } = useToast();
  const { t } = useI18n();
  const { loading, error, otpRequired, otpEmail, otpPhone, otpFlow } = useAppSelector(
    (s) => s.auth,
  );

  const [identifier, setIdentifier] = useState("");
  const [otpCode, setOtpCode] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [step, setStep] = useState<Step>("identifier");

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

  useEffect(() => {
    if (otpRequired && otpFlow === "forgot" && step === "identifier") {
      setStep("otp");
    }
  }, [otpRequired, otpFlow, step]);

  useEffect(() => {
    return () => {
      dispatch(clearOtpFlow());
    };
  }, [dispatch]);

  const submitIdentifier = (e: React.FormEvent) => {
    e.preventDefault();
    dispatch(forgotStartThunk(identifier)).then((res) => {
      if (res.meta.requestStatus === "fulfilled") {
        const payload = res.payload as { data: { otpRequired: boolean }; accountPhone: string };
        if (!payload.data.otpRequired) {
          // OTP disabled → go straight to new password (direct reset)
          setStep("newPassword");
        }
      }
    });
  };

  const submitOtp = (e: React.FormEvent) => {
    e.preventDefault();
    const accountPhone = otpPhone ?? identifier;
    dispatch(forgotVerifyOtpThunk({ accountPhone, otpCode })).then((res) => {
      if (res.meta.requestStatus === "fulfilled") {
        setStep("newPassword");
      }
    });
  };

  const submitNewPassword = (e: React.FormEvent) => {
    e.preventDefault();
    const accountIdentifier = otpPhone ?? identifier;
    const thunk = otpRequired
      ? forgotCompleteThunk({ identifier: accountIdentifier, newPassword, otpCode })
      : forgotResetDirectThunk({ identifier: accountIdentifier, newPassword });
    dispatch(thunk).then((res) => {
      if (res.meta.requestStatus === "fulfilled") {
        setStep("done");
        toast({ title: t("auth.forgot.success") });
      }
    });
  };

  const handleResend = async () => {
    const accountPhone = otpPhone ?? identifier;
    const res = await dispatch(resendForgotOtpThunk(accountPhone));
    if (res.meta.requestStatus === "fulfilled") {
      toast({ title: t("auth.otp.resent") });
      return true;
    }
    return false;
  };

  return (
    <AuthLayout>
      {step === "done" ? (
        <div>
          <h1 className="font-display text-3xl font-bold mb-4 tracking-tight">
            {t("auth.forgot.doneTitle")}
          </h1>
          <p className="text-muted-foreground text-sm mb-8">{t("auth.forgot.doneDesc")}</p>
          <button
            onClick={() => navigate("/login")}
            className="btn-pill btn-gradient text-white w-full py-3.5 text-sm "
          >
            {t("auth.login.btn")} <ArrowRight className="w-4 h-4" />
          </button>
        </div>
      ) : step === "newPassword" ? (
        <div>
          <h1 className="font-display text-3xl font-bold mb-4 tracking-tight">
            {t("auth.forgot.newPwdTitle")}
          </h1>
          <form onSubmit={submitNewPassword} className="space-y-4">
            <label className="grid gap-2 text-sm font-medium">
              {t("auth.forgot.newPwd")}
              <Input
                required
                type="password"
                autoComplete="new-password"
                value={newPassword}
                onChange={(e) => setNewPassword(e.target.value)}
                minLength={6}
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
                  {t("auth.forgot.resetBtn")} <ArrowRight className="w-4 h-4" />
                </>
              )}
            </button>
          </form>
        </div>
      ) : step === "otp" ? (
        <div>
          <h1 className="font-display text-3xl font-bold mb-4 tracking-tight">
            {t("auth.otp.title")}
          </h1>
          <p className="text-muted-foreground text-sm mb-8">
            {t("auth.otp.desc")} <span className="font-bold">{otpEmail ?? identifier}</span>
          </p>
          <form onSubmit={submitOtp} className="space-y-4">
            <label className="grid gap-2 text-sm font-medium">
              {t("a11yUi.otpCode")}
              <Input
                required
                value={otpCode}
                onChange={(e) => setOtpCode(e.target.value)}
                maxLength={6}
                autoComplete="one-time-code"
                inputMode="numeric"
                className="h-11 font-normal md:text-sm font-mono tracking-widest"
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
                  {t("auth.otp.verify")} <ArrowRight className="w-4 h-4" />
                </>
              )}
            </button>
          </form>
          <OtpResendButton
            countdownEnabled={step === "otp"}
            loading={loading}
            onResend={handleResend}
          />
        </div>
      ) : (
        <div>
          <h1 className="font-display text-3xl md:text-4xl font-bold mb-4 tracking-tight">
            {t("auth.forgot.title")}
          </h1>
          <p className="text-muted-foreground text-sm mb-8">{t("auth.forgot.desc")}</p>
          <form onSubmit={submitIdentifier} className="space-y-4">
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
            <button
              type="submit"
              disabled={loading}
              className="btn-pill btn-gradient text-white w-full py-3.5 text-sm disabled:opacity-60"
            >
              {loading ? (
                t("auth.processing")
              ) : (
                <>
                  {t("auth.forgot.btn")} <ArrowRight className="w-4 h-4" />
                </>
              )}
            </button>
          </form>
          <div className="text-center mt-6 pt-6 border-t border-border">
            <Link to="/login" className="text-sm font-bold text-primary link-underline">
              {t("auth.forgot.backLogin")}
            </Link>
          </div>
        </div>
      )}
    </AuthLayout>
  );
};

export default ForgotPassword;
