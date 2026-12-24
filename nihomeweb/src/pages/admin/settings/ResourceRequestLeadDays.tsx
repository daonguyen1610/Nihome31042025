import { CalendarClock } from "lucide-react";
import { adminApi } from "@/services/adminApi";
import DaysSetting from "./DaysSetting";

/** FR-052: a resource request sent with less notice than this needs a reason. */
export default function ResourceRequestLeadDays() {
  return (
    <DaysSetting
      sectionKey="resource-request-lead"
      icon={CalendarClock}
      textKey="procurement.settings.lead"
      inputId="resource-request-lead-days"
      load={adminApi.resourceRequestLeadDays}
      save={adminApi.setResourceRequestLeadDays}
    />
  );
}
