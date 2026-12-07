import { useRef } from "react";
import { Upload, Image as ImageIcon, X } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { Input } from "@/components/ui/input";

interface FeaturedImageUploaderProps {
  imageUrl: string;
  pendingPreview: string | null;
  pendingFileName?: string;
  onUrlChange: (url: string) => void;
  onFileSelected: (file: File) => void;
  onClearPending?: () => void;
  disabled?: boolean;
}

const FeaturedImageUploader = ({
  imageUrl,
  pendingPreview,
  pendingFileName,
  onUrlChange,
  onFileSelected,
  onClearPending,
  disabled,
}: FeaturedImageUploaderProps) => {
  const { t } = useI18n();
  const inputRef = useRef<HTMLInputElement | null>(null);
  const displayUrl = pendingPreview ?? imageUrl;
  const hasImage = Boolean(displayUrl);

  const handleClick = () => inputRef.current?.click();

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    onFileSelected(file);
    e.target.value = "";
  };

  return (
    <div className="space-y-3">
      <input
        ref={inputRef}
        type="file"
        accept="image/*"
        className="hidden"
        onChange={handleChange}
        disabled={disabled}
      />

      {hasImage ? (
        <div className="relative aspect-[16/10] overflow-hidden rounded-lg border bg-muted">
          <img
            loading="lazy"
            decoding="async"
            src={displayUrl}
            alt=""
            className="w-full h-full object-cover"
            onError={(e) => ((e.target as HTMLImageElement).src = "/placeholder.svg")}
          />
          {pendingPreview && (
            <span className="absolute top-2 left-2 text-xs px-2 py-1 rounded bg-warning-strong text-white font-bold uppercase tracking-wider">
              {t("media.featured.pendingBadge")}
            </span>
          )}
          <div className="absolute inset-x-0 bottom-0 p-2 flex gap-2 bg-gradient-to-t from-black/60 to-transparent">
            <button
              type="button"
              onClick={handleClick}
              disabled={disabled}
              className="flex-1 inline-flex items-center justify-center gap-1.5 px-3 py-1.5 text-xs font-bold rounded-md bg-card text-black hover:bg-card/90 disabled:opacity-50"
            >
              <Upload className="w-3.5 h-3.5" />
              {pendingPreview ? t("media.featured.changeAnother") : t("media.featured.change")}
            </button>
            {pendingPreview && onClearPending && (
              <button
                type="button"
                onClick={onClearPending}
                disabled={disabled}
                className="inline-flex items-center justify-center px-2 py-1.5 text-xs font-bold rounded-md bg-card/90 text-danger-strong hover:bg-card"
                aria-label={t("media.featured.cancelPending")}
              >
                <X className="w-3.5 h-3.5" />
              </button>
            )}
          </div>
        </div>
      ) : (
        <button
          type="button"
          onClick={handleClick}
          disabled={disabled}
          className="flex aspect-[16/10] w-full flex-col items-center justify-center gap-2 rounded-lg border-2 border-dashed transition hover:bg-muted/50 disabled:opacity-50"
        >
          <ImageIcon className="w-8 h-8 text-muted-foreground" />
          <span className="text-sm font-bold">{t("media.featured.empty.title")}</span>
          <span className="text-xs text-muted-foreground">{t("media.featured.empty.hint")}</span>
        </button>
      )}

      {pendingFileName && (
        <p className="text-xs text-warning-strong font-medium">
          {t("media.featured.pendingHint").replace("{name}", pendingFileName)}
        </p>
      )}

      <details className="group">
        <summary className="cursor-pointer select-none text-xs text-muted-foreground hover:text-foreground">
          {t("media.url.toggle")}
        </summary>
        <Input
          aria-label={t("a11yUi.mediaUrl")}
          className="mt-2 h-9"
          value={imageUrl}
          onChange={(e) => onUrlChange(e.target.value)}
          placeholder={t("media.url.placeholder")}
        />
      </details>
    </div>
  );
};

export default FeaturedImageUploader;
