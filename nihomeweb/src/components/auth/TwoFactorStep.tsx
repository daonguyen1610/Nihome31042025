import { useEffect, useRef, useState, type FormEvent } from "react";
import { isAxiosError } from "axios";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { codedErrorMessage } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { authApi, type AuthResponse, type TwoFactorChallenge } from "@/services/authApi";

const primaryButton =
  "btn-pill btn-gradient min-h-11 w-full px-4 py-3.5 text-sm text-white focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:opacity-60";
const secondaryButton =
  "min-h-11 rounded-full px-4 py-2 text-sm font-medium text-primary hover:underline focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-60";

interface TwoFactorStepProps {
  challenge: TwoFactorChallenge;
  onBack: (expired?: boolean) => void;
  onSignedIn: (auth: AuthResponse) => void;
}

export function TwoFactorStep({ challenge, onBack, onSignedIn }: TwoFactorStepProps) {
  const { t } = useI18n();
  const headingRef = useRef<HTMLHeadingElement>(null);
  const startRequest = useRequestGuard();
  const [code, setCode] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [copyFeedback, setCopyFeedback] = useState<"copied" | "copyFailed" | null>(null);
  const [recoveryAuth, setRecoveryAuth] = useState<AuthResponse | null>(null);
  const recoveryCodes = recoveryAuth?.recoveryCodes;
  const { twoFactor, secret, qrCode } = challenge;
  const setup = twoFactor === "setup";
  const step = recoveryAuth ? "recovery" : twoFactor;

  useEffect(() => {
    headingRef.current?.focus();
  }, [step]);

  const copy = async (value: string) => {
    const isCurrent = startRequest();
    setCopyFeedback(null);
    try {
      await navigator.clipboard.writeText(value);
      if (isCurrent()) setCopyFeedback("copied");
    } catch {
      if (isCurrent()) setCopyFeedback("copyFailed");
    }
  };

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (submitting || !code.trim()) return;
    const isCurrent = startRequest();
    setSubmitting(true);
    setError(null);
    setCopyFeedback(null);
    try {
      const { data } = await authApi.twoFactor(challenge.challenge, code.trim());
      if (!isCurrent()) return;
      if (setup) {
        if (!data.recoveryCodes?.length) {
          setError(t("auth.err.unexpected"));
          return;
        }
        setCode("");
        setRecoveryAuth(data);
      } else {
        onSignedIn(data);
      }
    } catch (err) {
      if (!isCurrent()) return;
      const response = isAxiosError<{ code: string }>(err) ? err.response : undefined;
      if (response?.data?.code === "TWO_FACTOR_EXPIRED") {
        onBack(true);
        return;
      }
      setError(
        codedErrorMessage(response?.data, t) ??
          t(isAxiosError(err) && !response ? "auth.err.networkError" : "auth.err.unexpected"),
      );
    } finally {
      if (isCurrent()) setSubmitting(false);
    }
  };

  const copyMessage = copyFeedback && (
    <p
      role={copyFeedback === "copyFailed" ? "alert" : "status"}
      className={copyFeedback === "copyFailed" ? "text-sm text-destructive" : "text-sm"}
    >
      {t(`auth.twoFactor.${copyFeedback}`)}
    </p>
  );

  return (
    <>
      <h1
        ref={headingRef}
        tabIndex={-1}
        className="mb-3 scroll-mt-24 text-center font-display text-3xl font-extrabold tracking-tight md:text-4xl"
      >
        {t(`auth.twoFactor.${step}.title`)}
      </h1>
      <p id="two-factor-intro" className="mb-6 text-center text-sm text-muted-foreground">
        {t(`auth.twoFactor.${step}.intro`)}
      </p>

      {recoveryAuth && recoveryCodes ? (
        <div className="space-y-4">
          <ul className="grid select-text grid-cols-2 gap-2 rounded-xl bg-secondary p-3 text-center font-mono text-sm">
            {recoveryCodes.map((recoveryCode) => (
              <li key={recoveryCode} className="min-w-0 [overflow-wrap:anywhere]">
                {recoveryCode}
              </li>
            ))}
          </ul>
          <div className="text-center">
            <button
              type="button"
              className={secondaryButton}
              onClick={() => void copy(recoveryCodes.join("\n"))}
            >
              {t("auth.twoFactor.recovery.copyAll")}
            </button>
            {copyMessage}
          </div>
          <button type="button" className={primaryButton} onClick={() => onSignedIn(recoveryAuth)}>
            {t("auth.twoFactor.recovery.continue")}
          </button>
        </div>
      ) : (
        <>
          {setup && (
            <div className="mb-3 space-y-2 text-sm text-muted-foreground">
              <p>{t("auth.twoFactor.setup.scan")}</p>
              {qrCode && (
                <img
                  src={qrCode}
                  alt={t("auth.twoFactor.setup.qrAlt")}
                  width={144}
                  height={144}
                  className="mx-auto h-auto max-w-full rounded-lg bg-white"
                />
              )}
              {secret && (
                <details>
                  <summary className="min-h-11 cursor-pointer py-2.5 text-center font-medium text-primary focus-visible:ring-2 focus-visible:ring-ring">
                    {t("auth.twoFactor.setup.manualToggle")}
                  </summary>
                  <p>{t("auth.twoFactor.setup.manual")}</p>
                  <p className="mt-2 select-text rounded-xl bg-secondary px-3 py-2 font-mono text-foreground [overflow-wrap:anywhere]">
                    {secret.match(/.{1,4}/g)?.join(" ")}
                  </p>
                  <button
                    type="button"
                    className={secondaryButton}
                    disabled={submitting}
                    onClick={() => void copy(secret)}
                  >
                    {t("auth.twoFactor.setup.copyKey")}
                  </button>
                  {copyMessage}
                </details>
              )}
            </div>
          )}

          <form onSubmit={submit} className="space-y-4">
            <div className="space-y-2">
              <label htmlFor="two-factor-code" className="block text-sm font-medium">
                {t(setup ? "auth.twoFactor.setup.enter" : "auth.twoFactor.codeOrRecovery")}
              </label>
              <input
                id="two-factor-code"
                type="text"
                required
                inputMode={setup ? "numeric" : "text"}
                autoComplete="one-time-code"
                spellCheck={false}
                maxLength={20}
                aria-describedby={`two-factor-intro${error ? " two-factor-error" : ""}`}
                readOnly={submitting}
                value={code}
                onChange={(event) => setCode(event.target.value)}
                className="w-full rounded-full border border-transparent bg-secondary px-5 py-3.5 text-sm outline-none transition focus:border-primary focus:bg-background"
              />
            </div>
            {error && (
              <p id="two-factor-error" role="alert" className="text-sm text-destructive">
                {error}
              </p>
            )}
            <button type="submit" disabled={submitting} className={primaryButton}>
              {t(submitting ? "auth.processing" : `auth.twoFactor.${twoFactor}.submit`)}
            </button>
          </form>

          <div className="mt-2 text-center">
            <button
              type="button"
              disabled={submitting}
              className={secondaryButton}
              onClick={() => onBack()}
            >
              {t("auth.twoFactor.back")}
            </button>
          </div>
        </>
      )}
    </>
  );
}
