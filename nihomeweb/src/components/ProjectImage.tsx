import { useState } from "react";
import { Building2 } from "lucide-react";
import type { ProjectResponse } from "@/services/contentApi";

export default function ProjectImage({ project }: { project: ProjectResponse }) {
  const [failed, setFailed] = useState<string[]>([]);
  const image = [project.imageUrl, ...(project.gallery ?? [])].find(
    (url) => url && !failed.includes(url),
  );
  return image ? (
    <img
      className="absolute inset-0 size-full object-cover"
      alt=""
      src={image}
      loading="lazy"
      decoding="async"
      onError={() => setFailed((prev) => [...prev, image])}
    />
  ) : (
    <Building2 className="size-10 text-muted-foreground" aria-hidden />
  );
}
