import { CalendarClock } from "lucide-react";
import { myWorkApi } from "@/services/admin/myWorkApi";
import DaysSetting from "./DaysSetting";

/** How many days before the deadline a task shows as "sắp đến hạn" in Việc của tôi. */
export default function MyWorkDueSoon() {
  return (
    <DaysSetting
      sectionKey="my-work"
      icon={CalendarClock}
      textKey="myWork.settings"
      inputId="my-work-due-soon-days"
      load={myWorkApi.dueSoonSetting}
      save={myWorkApi.setDueSoonSetting}
    />
  );
}
