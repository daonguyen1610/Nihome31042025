const TRAILING_LINK = /\s*[^.。!?\n:：]*[:：]\s*https?:\/\/\S+\s*$/;

/**
 * An in-app notification already opens its page when clicked, so the "Open ...: <address>" line
 * that its email copy needs is dropped here instead of showing a raw URL.
 */
export const notificationBodyText = (body: string): string => body.replace(TRAILING_LINK, "");
