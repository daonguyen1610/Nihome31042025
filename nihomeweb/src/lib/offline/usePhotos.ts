import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useAppSelector } from "@/store";
import { tokenUserId } from "@/lib/session";
import { changes, currentOwner, pending, projects } from "./store";
import type { Photo } from "./queue";

export function usePhotos() {
  const token = useAppSelector((state) => state.auth.accessToken);
  const owner = tokenUserId(token ?? "");
  const userId = owner === currentOwner() ? owner : null;
  const [received, setReceived] = useState<Photo>();
  const [storageError, setStorageError] = useState(false);
  const { data, refetch, isError, isPending } = useQuery({
    queryKey: ["offline-punch", userId],
    queryFn: async () => ({ ...(await pending(userId)), projects: await projects(userId) }),
    enabled: Boolean(userId),
    networkMode: "always",
    retry: false,
    gcTime: 0,
  });
  useEffect(() => {
    const refresh = () => {
      setStorageError(false);
      if (userId) void refetch();
    };
    const failed = () => setStorageError(true);
    const acknowledge = (event: CustomEvent<Photo>) => setReceived(event.detail);
    changes.addEventListener("change", refresh);
    changes.addEventListener("storageError", failed);
    changes.addEventListener("received", acknowledge);
    return () => {
      changes.removeEventListener("change", refresh);
      changes.removeEventListener("storageError", failed);
      changes.removeEventListener("received", acknowledge);
    };
  }, [refetch, userId]);
  return {
    userId,
    rows: data?.rows ?? [],
    other: data?.other,
    projects: data?.projects ?? [],
    received: received?.userId === userId ? received : undefined,
    isError: isError || storageError,
    isPending,
  };
}
