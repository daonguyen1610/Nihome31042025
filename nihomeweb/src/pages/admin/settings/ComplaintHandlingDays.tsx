import { CalendarClock } from "lucide-react";
import { complaintsApi } from "@/services/complaintsApi";
import DaysSetting from "./DaysSetting";

const loadComplaintDays = () => complaintsApi.handlingDaysSetting("Complaint");
const loadWarrantyDays = () => complaintsApi.handlingDaysSetting("Warranty");

export default function ComplaintHandlingDays() {
  return (
    <>
      <DaysSetting
        sectionKey="complaint-handling-days"
        icon={CalendarClock}
        textKey="complaints.settings.complaintDays"
        inputId="complaint-handling-days-input"
        load={loadComplaintDays}
        save={(days) => complaintsApi.setHandlingDaysSetting("Complaint", days)}
      />
      <DaysSetting
        sectionKey="warranty-handling-days"
        icon={CalendarClock}
        textKey="complaints.settings.warrantyDays"
        inputId="warranty-handling-days-input"
        load={loadWarrantyDays}
        save={(days) => complaintsApi.setHandlingDaysSetting("Warranty", days)}
      />
    </>
  );
}
