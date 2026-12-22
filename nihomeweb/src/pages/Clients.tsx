import { useState } from "react";
import Layout from "@/components/layout/Layout";
import PageHeader from "@/components/PageHeader";
import { ExternalLink } from "lucide-react";
import { cn } from "@/lib/utils";
import { useI18n } from "@/lib/i18n";
import { useLogos } from "@/hooks/useContentApi";
import { PageEmpty, PageLoading, PageError } from "@/components/PageState";
import type { LogoResponse } from "@/services/contentApi";
import { groupNumber } from "@/lib/numberFormat";

const LogoCard = ({ item }: { item: LogoResponse }) => {
  const inner = (
    <div className="bg-card rounded-xl border border-border h-44 md:h-48 flex flex-col items-center justify-center p-6 hover-lift transition-all relative group">
      <div className="flex-1 flex items-center justify-center w-full">
        <img
          src={item.imageUrl}
          alt={item.name}
          className="max-h-24 max-w-full object-contain "
          loading="lazy"
        />
      </div>
      <p className="mt-3 text-xs font-bold uppercase tracking-wider text-foreground/75 text-center line-clamp-1">
        {item.name}
      </p>
      {item.href && (
        <ExternalLink className="absolute top-3 right-3 w-3.5 h-3.5 text-muted-foreground text-muted-foreground" />
      )}
    </div>
  );
  return item.href ? (
    <a href={item.href} target="_blank" rel="noopener noreferrer">
      {inner}
    </a>
  ) : (
    <div>{inner}</div>
  );
};

const Clients = () => {
  const { t } = useI18n();
  const { data: logos, loading, error, refetch } = useLogos();
  const tabs = [
    { id: "clients" as const, label: t("cli.tab.clients"), data: logos?.clients ?? [] },
    { id: "partners" as const, label: t("cli.tab.partners"), data: logos?.partners ?? [] },
    { id: "suppliers" as const, label: t("cli.tab.suppliers"), data: logos?.suppliers ?? [] },
  ];

  const [active, setActive] = useState<"clients" | "partners" | "suppliers">("clients");
  const current = tabs.find((tab) => tab.id === active)!;

  if (loading)
    return (
      <Layout>
        <PageLoading />
      </Layout>
    );
  if (error)
    return (
      <Layout>
        <PageError message={error} onRetry={refetch} />
      </Layout>
    );

  return (
    <Layout>
      <PageHeader title={t("cli.title")} description={t("cli.desc")} />

      <section className="py-8 lg:py-12">
        <div className="container-custom">
          <div className="flex flex-wrap gap-2 mb-8">
            {tabs.map((tab) => (
              <button
                key={tab.id}
                aria-pressed={active === tab.id}
                onClick={() => setActive(tab.id)}
                className={cn(
                  "public-filter",
                  active === tab.id
                    ? "border-primary text-primary bg-brand-soft"
                    : "border-transparent text-muted-foreground hover:text-foreground hover:bg-muted",
                )}
              >
                {tab.label}{" "}
                <span className="ml-1 tabular-nums">({groupNumber(tab.data.length)})</span>
              </button>
            ))}
          </div>

          {!current.data.length && <PageEmpty message={t("common.noData")} />}
          <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-5">
            {current.data.map((item, i) => (
              <LogoCard key={`${item.name}-${i}`} item={item} />
            ))}
          </div>
        </div>
      </section>
    </Layout>
  );
};

export default Clients;
