import { useEffect, useMemo, useState } from "react";
import type { SearchableSelectOption } from "@/components/ui/searchable-select";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";
import { personOption } from "@/lib/people";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi, type UserDirectoryItemResponse } from "@/services/adminApi";
import { useAppSelector } from "@/store";

/**
 * Who a record can be given to: the signed-in user, plus the people directory
 * when others may be chosen. The form preselects none of them.
 */
export function useResponsibleOptions(includeOthers: boolean) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const me = useAppSelector((state) => state.auth.user);
  const canList = includeOthers && has(ADMIN_PERMS.peopleDirectory);
  const [people, setPeople] = useState<UserDirectoryItemResponse[]>([]);

  useEffect(() => {
    if (!canList) return;
    let cancelled = false;
    void adminApi
      .getPeopleDirectory()
      .then(({ data }) => {
        if (!cancelled) setPeople(data.items.filter((person) => person.isActive));
      })
      // The signed-in user stays selectable; the page reports its own load errors.
      .catch(() => undefined);
    return () => {
      cancelled = true;
    };
  }, [canList]);

  return useMemo(() => {
    const others = canList ? people.map((person) => personOption(person, t)) : [];
    if (!me || others.some((option) => option.value === String(me.userId))) return others;
    return [{ value: String(me.userId), label: me.fullName }, ...others];
  }, [canList, people, me, t]);
}

/** Keeps the person already on a record listed when the caller cannot list others. */
export function withCurrentPerson(
  options: SearchableSelectOption[],
  userId: number | null | undefined,
  name: string | null | undefined,
): SearchableSelectOption[] {
  if (!userId || options.some((option) => option.value === String(userId))) return options;
  return [...options, { value: String(userId), label: name ?? `#${userId}` }];
}
