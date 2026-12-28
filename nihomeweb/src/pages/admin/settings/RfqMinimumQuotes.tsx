import { FileText } from "lucide-react";
import { rfqApi } from "@/services/rfqApi";
import DaysSetting from "./DaysSetting";

export default function RfqMinimumQuotes() {
  return (
    <DaysSetting
      sectionKey="rfq-minimum-quotes"
      icon={FileText}
      textKey="rfq.settings.minimumQuotes"
      inputId="rfq-minimum-quotes"
      load={rfqApi.minimumQuotesSetting}
      save={rfqApi.setMinimumQuotesSetting}
    />
  );
}
