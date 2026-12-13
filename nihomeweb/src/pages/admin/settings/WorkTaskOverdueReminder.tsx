import { BellRing } from "lucide-react";
import { myWorkApi } from "@/services/admin/myWorkApi";
import DaysSetting from "./DaysSetting";

/** Days between two overdue reminders of one work task (QT-08 step 6). */
export default function WorkTaskOverdueReminder() {
  return (
    <DaysSetting
      sectionKey="work-task-overdue"
      icon={BellRing}
      textKey="myWork.overdueEscalation"
      inputId="work-task-overdue-interval"
      load={myWorkApi.overdueReminderSetting}
      save={myWorkApi.setOverdueReminderSetting}
    />
  );
}
