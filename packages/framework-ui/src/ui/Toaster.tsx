import { Toaster as SonnerToaster, toast, type ToasterProps } from "sonner";

/**
 * The app's toasts: a product mounts one `<Toaster />` near its root, and the product and every module
 * package call `toast.success(...)` or `toast.error(...)` from here, so they all reach the same one.
 * `theme` follows the colour scheme the app applies (`applyColorScheme`); pass "light" or "dark" to fix it.
 */
export function Toaster(props: ToasterProps) {
  return <SonnerToaster position="top-right" closeButton gap={10} expand visibleToasts={4} theme="system" {...props} />;
}

export { toast, type ToasterProps };
