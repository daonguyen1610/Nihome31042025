import { Button } from "@/components/ui/button";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { useI18n } from "@/lib/i18n";
import type { DesignDirectMember, DesignExecutorRole } from "@/services/adminApi";

const roles: DesignExecutorRole[] = [
  "Architect",
  "StructuralEngineer",
  "MepEngineer",
  "InteriorDesigner",
];
type Option = { value: string; label: string };

export interface DesignCreateFieldsValue {
  projectManagerUserId?: number | null;
  designLeadUserId?: number | null;
  directMembers: DesignDirectMember[];
  startDate?: string | null;
  deadline?: string | null;
  note?: string | null;
}

export function DesignProjectCreateFields({
  value,
  onChange,
  people,
  contractDateSource,
}: {
  value: DesignCreateFieldsValue;
  onChange: (patch: Partial<DesignCreateFieldsValue>) => void;
  people: Option[];
  contractDateSource?: string;
}) {
  const { t } = useI18n();
  const available = people.filter(
    (person) =>
      Number(person.value) !== value.projectManagerUserId &&
      Number(person.value) !== value.designLeadUserId &&
      !value.directMembers.some((member) => member.userId === Number(person.value)),
  );
  const roleOptions = roles.map((role) => ({
    value: role,
    label: t(`designProjects.team.role.${role}`),
  }));
  return (
    <>
      {people.length > 0 && (
        <>
          <FieldScope>
            <Label>{t("designProjects.field.pm")}</Label>
            <SearchableSelect
              value={String(value.projectManagerUserId ?? "")}
              onChange={(id) => onChange({ projectManagerUserId: id ? Number(id) : null })}
              options={people}
              placeholder={t("designProjects.form.designManagerNone")}
            />
          </FieldScope>
          <FieldScope>
            <Label>{t("designProjects.field.designLead")}</Label>
            <SearchableSelect
              value={String(value.designLeadUserId ?? "")}
              onChange={(id) => onChange({ designLeadUserId: id ? Number(id) : null })}
              options={people}
              placeholder={t("designProjects.form.leadNone")}
            />
          </FieldScope>
          <fieldset className="grid gap-2 md:col-span-2">
            <legend className="mb-1 text-sm font-medium">
              {t("designProjects.create.directMembers")}
            </legend>
            <SearchableSelect
              ariaLabel={t("designProjects.create.directMembers")}
              value=""
              options={available}
              onChange={(id) =>
                id &&
                onChange({
                  directMembers: [
                    ...value.directMembers,
                    { userId: Number(id), roleCode: "" as DesignExecutorRole },
                  ],
                })
              }
              placeholder={t("designProjects.create.pickPerson")}
            />
            {value.directMembers.map((member) => {
              const name = people.find((person) => Number(person.value) === member.userId)?.label;
              return (
                <div
                  className="grid items-center gap-2 sm:grid-cols-[1fr_1fr_auto]"
                  key={member.userId}
                >
                  <span className="text-sm">{name}</span>
                  <SearchableSelect
                    ariaLabel={t("designProjects.create.roleFor", { name: name ?? "" })}
                    value={member.roleCode}
                    options={roleOptions}
                    placeholder={t("designProjects.create.pickRole")}
                    onChange={(roleCode) =>
                      onChange({
                        directMembers: value.directMembers.map((item) =>
                          item.userId === member.userId
                            ? { ...item, roleCode: roleCode as DesignExecutorRole }
                            : item,
                        ),
                      })
                    }
                  />
                  <Button
                    type="button"
                    variant="ghost"
                    onClick={() =>
                      onChange({
                        directMembers: value.directMembers.filter(
                          (item) => item.userId !== member.userId,
                        ),
                      })
                    }
                  >
                    {t("common.delete")}
                  </Button>
                </div>
              );
            })}
          </fieldset>
        </>
      )}
      {contractDateSource && (
        <p className="text-xs text-muted-foreground md:col-span-2">
          {t("designProjects.form.datesFromContract", { code: contractDateSource })}
        </p>
      )}
      <FieldScope>
        <Label>{t("designProjects.field.startDate")}</Label>
        <Input
          type="date"
          value={value.startDate?.slice(0, 10) ?? ""}
          onChange={(e) => onChange({ startDate: e.target.value || null })}
        />
      </FieldScope>
      <FieldScope>
        <Label>{t("designProjects.field.deadline")}</Label>
        <Input
          type="date"
          value={value.deadline?.slice(0, 10) ?? ""}
          onChange={(e) => onChange({ deadline: e.target.value || null })}
        />
      </FieldScope>
      <FieldScope className="md:col-span-2">
        <Label>{t("designProjects.field.note")}</Label>
        <Textarea
          rows={3}
          maxLength={4000}
          value={value.note ?? ""}
          onChange={(e) => onChange({ note: e.target.value })}
        />
      </FieldScope>
    </>
  );
}
