import { useLocation, useNavigate, useSearchParams } from "react-router-dom";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";
import { activeBchTab, bchTabs, type BchSection } from "./bchNavigation";
import {
  ConstructionWorkspaceShell,
  constructionRecordKeys,
  type ConstructionWorkspaceShellProps,
} from "./ConstructionWorkspaceShell";

export function useBchTab(section: BchSection) {
  const { has } = usePermissions();
  const [params] = useSearchParams();
  return activeBchTab(bchTabs(section, has), requestedTab(section, params));
}

function requestedTab(section: BchSection, params: URLSearchParams) {
  return params.get("tab") ?? (section === "safety" && params.has("violationId") ? "hse" : null);
}

export function BchWorkspaceShell({
  section,
  children,
  ...props
}: ConstructionWorkspaceShellProps & { section: BchSection }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const { pathname, search } = useLocation();
  const navigate = useNavigate();
  const tabs = bchTabs(section, has);
  const active = activeBchTab(tabs, requestedTab(section, new URLSearchParams(search)));

  function changeTab(value: string) {
    // The tab list reports the choice on press and again on focus; one history entry is enough.
    if (new URLSearchParams(window.location.search).get("tab") === value) return;
    const next = new URLSearchParams(search);
    next.set("tab", value);
    // Record and dashboard filters belong to the register that opened them.
    for (const key of [...constructionRecordKeys, "overdue", "status", "p", "fromAll", "view"]) {
      next.delete(key);
    }
    void navigate({ pathname, search: next.toString() });
  }

  return (
    <ConstructionWorkspaceShell {...props}>
      {(scope) => (
        <Tabs value={active} onValueChange={changeTab} className="min-w-0 space-y-4">
          <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
            {tabs.map((tab) => (
              <TabsTrigger value={tab.value} key={tab.value}>
                {t(tab.labelKey)}
              </TabsTrigger>
            ))}
          </ScrollableTabsList>
          {active && (
            <TabsContent key={active} value={active}>
              {children(scope)}
            </TabsContent>
          )}
        </Tabs>
      )}
    </ConstructionWorkspaceShell>
  );
}
