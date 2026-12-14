import { useI18n } from "@/lib/i18n";

export type BlockedReason = "notApprover" | "notOwner" | "notCreator" | "notTeam" | "ownRecord";

/** Why a greyed button cannot be used, in the words of the person looking at it. */
export default function BlockedNote({ reason }: { reason: BlockedReason }) {
  const { t } = useI18n();
  return <p className="w-full text-xs text-muted-foreground">{t(`common.blocked.${reason}`)}</p>;
}
