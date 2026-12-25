import { useId, useMemo, useState } from "react";
import { Search, X } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { useI18n } from "@/lib/i18n";
import type { ApproverOptions } from "@/services/adminApi";

interface Choice {
  value: string;
  label: string;
}

/** Lower case without accents, so "truong bo phan" finds "Trưởng bộ phận". */
const fold = (text: string) =>
  text
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .replace(/đ/g, "d")
    .toLowerCase();

interface Props {
  /** The roles and role groups the step may use; null while they load. */
  options: ApproverOptions | null;
  roles: string[];
  roleGroups: string[];
  onChange: (next: { roles: string[]; roleGroups: string[] }) => void;
}

/**
 * Picks the roles and role groups that approve one workflow step: a search box that looks through
 * both, two tabs (role groups, roles), the ticked ones as removable chips, and the people they reach.
 */
export function ApproverRolePicker({ options, roles, roleGroups, onChange }: Props) {
  const { t } = useI18n();
  const searchId = useId();
  const [query, setQuery] = useState("");

  const { roleChoices, groupChoices } = useMemo(() => {
    const roleOptions = options?.roles ?? [];
    const roleChoices: Choice[] = roleOptions.map((role) => {
      const base = role.labelKey ? t(role.labelKey) : role.name;
      const isAnyDepartment =
        !role.value.includes(":") &&
        roleOptions.some((other) => other.value.startsWith(`${role.value}:`));
      const department = role.departmentLabelKey
        ? t(role.departmentLabelKey)
        : isAnyDepartment
          ? t("workflow.approverRoles.allDepartments")
          : null;
      return {
        value: role.value,
        label: department ? `${base} · ${department}` : base,
      };
    });
    const groupChoices: Choice[] = (options?.roleGroups ?? []).map((group) => ({
      value: group.value,
      label: t(group.labelKey),
    }));
    return { roleChoices, groupChoices };
  }, [options, t]);

  const needle = fold(query.trim());
  const visible = (choices: Choice[]) =>
    needle ? choices.filter((choice) => fold(choice.label).includes(needle)) : choices;

  const labelOf = (choices: Choice[], value: string) =>
    choices.find((choice) => choice.value === value)?.label ?? value;

  const toggle = (kind: "roles" | "roleGroups", value: string, on: boolean) => {
    const current = kind === "roles" ? roles : roleGroups;
    const next = on ? [...current, value] : current.filter((item) => item !== value);
    onChange({
      roles: kind === "roles" ? next : roles,
      roleGroups: kind === "roleGroups" ? next : roleGroups,
    });
  };

  const people = useMemo(() => {
    const byId = new Map<number, string>();
    for (const role of options?.roles ?? [])
      if (roles.includes(role.value))
        for (const person of role.people) byId.set(person.id, person.name);
    for (const group of options?.roleGroups ?? [])
      if (roleGroups.includes(group.value))
        for (const person of group.people) byId.set(person.id, person.name);
    return [...byId.values()].sort((a, b) => a.localeCompare(b));
  }, [options, roles, roleGroups]);

  const selected = [
    ...roleGroups.map((value) => ({
      kind: "roleGroups" as const,
      value,
      label: labelOf(groupChoices, value),
    })),
    ...roles.map((value) => ({
      kind: "roles" as const,
      value,
      label: labelOf(roleChoices, value),
    })),
  ];

  const list = (kind: "roles" | "roleGroups", choices: Choice[]) => {
    const shown = visible(choices);
    const ticked = kind === "roles" ? roles : roleGroups;
    if (shown.length === 0)
      return (
        <p className="px-1 py-3 text-xs text-muted-foreground">
          {query.trim()
            ? t("workflow.approverRoles.noMatch", { query: query.trim() })
            : t("workflow.approverRoles.nothingToPick")}
        </p>
      );
    return (
      <ul className="max-h-48 divide-y overflow-y-auto rounded-md border bg-background">
        {shown.map((choice) => (
          <li key={choice.value}>
            <label className="flex cursor-pointer items-center gap-2.5 px-3 py-2 text-sm hover:bg-muted/50 pointer-coarse:min-h-11">
              <Checkbox
                checked={ticked.includes(choice.value)}
                onCheckedChange={(on) => toggle(kind, choice.value, on === true)}
              />
              <span className="min-w-0 flex-1 break-words">{choice.label}</span>
            </label>
          </li>
        ))}
      </ul>
    );
  };

  return (
    <div className="space-y-2">
      {selected.length > 0 ? (
        <ul className="flex flex-wrap gap-1.5" aria-label={t("workflow.approverRoles.selected")}>
          {selected.map((item) => (
            <li key={`${item.kind}:${item.value}`}>
              <Badge
                variant="secondary"
                className="gap-1 rounded-md border-border py-1 pl-2 pr-1 text-xs"
              >
                {item.label}
                <button
                  type="button"
                  onClick={() => toggle(item.kind, item.value, false)}
                  aria-label={t("workflow.approverRoles.remove", { name: item.label })}
                  className="rounded-sm p-0.5 text-muted-foreground hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:p-2"
                >
                  <X className="h-3 w-3" aria-hidden />
                </button>
              </Badge>
            </li>
          ))}
        </ul>
      ) : (
        <p className="text-xs text-muted-foreground">{t("workflow.approverRoles.noneSelected")}</p>
      )}

      <div className="relative">
        <Search
          className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
          aria-hidden
        />
        <Input
          id={searchId}
          type="search"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          placeholder={t("workflow.approverRoles.search")}
          aria-label={t("workflow.approverRoles.search")}
          className="h-9 pl-9"
        />
      </div>

      <Tabs defaultValue="groups">
        <TabsList className="grid w-full grid-cols-2">
          <TabsTrigger value="groups">{t("workflow.approverRoles.tabGroups")}</TabsTrigger>
          <TabsTrigger value="roles">{t("workflow.approverRoles.tabRoles")}</TabsTrigger>
        </TabsList>
        <TabsContent value="groups" className="mt-2">
          {list("roleGroups", groupChoices)}
        </TabsContent>
        <TabsContent value="roles" className="mt-2">
          {list("roles", roleChoices)}
        </TabsContent>
      </Tabs>

      <p className="text-xs text-muted-foreground">
        <span className="font-medium text-foreground">
          {t("workflow.approverRoles.eligible")}:{" "}
        </span>
        {selected.length === 0
          ? t("workflow.approverRoles.pickFirst")
          : people.length === 0
            ? t("workflow.approverRoles.nobody")
            : people.join(", ")}
      </p>
    </div>
  );
}
