import { useLocation } from "react-router-dom";
import { useEffect } from "react";
import { useI18n } from "@/lib/i18n";
import { createLogger } from "@/lib/logger";

const logger = createLogger("nihomeweb/src/pages/NotFound.tsx");

const NotFound = () => {
  const location = useLocation();
  const { t } = useI18n();

  useEffect(() => {
    logger.warning(`User attempted to access non-existent route: ${location.pathname}`, {
      messageType: "navigation",
    });
  }, [location.pathname]);

  return (
    <div className="flex min-h-screen items-center justify-center bg-workspace p-6">
      <div className="text-center">
        <h1 className="mb-4 text-4xl font-bold">404</h1>
        <p className="mb-4 text-xl text-muted-foreground">{t("nf.oops")}</p>
        <a href="/" className="btn-pill bg-primary text-primary-foreground px-5 text-sm">
          {t("nf.home")}
        </a>
      </div>
    </div>
  );
};

export default NotFound;
