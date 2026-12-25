// The three steps of an upload (a presigned address, the bytes, finalize), as the Files module does them. The bytes
// stay in the page's memory, as a data address that the finished upload hands back as its public URL.
import { json, type Route } from "./http.js";

const UPLOAD_PATH = "/storage/mock-upload/";

type StoredFile = { id: string; name: string; contentType: string; sizeBytes: number; ownerType: string; dataUrl: string | null };

export type MockFiles = Map<string, StoredFile>;

/** The routes of the Files module. `files` is the memory they and `installMockUploads` share. */
export function fileRoutes(files: MockFiles = new Map()): Route[] {
  const dto = (id: string) => {
    const file = files.get(id);
    return {
      id,
      ownerType: file?.ownerType ?? "",
      ownerId: null,
      originalFileName: file?.name ?? "",
      contentType: file?.contentType ?? "",
      sizeBytes: file?.sizeBytes ?? 0,
      visibility: "Public",
      status: "Available",
      scanStatus: 0,
      createdAtUtc: new Date().toISOString(),
      publicUrl: file?.dataUrl ?? null,
    };
  };
  return [
    {
      method: "POST",
      pattern: /^\/api\/v1\/files\/upload-url$/,
      handle: ({ body }) => {
        const input = body as { fileName: string; contentType: string; sizeBytes: number; ownerType: string };
        const id = crypto.randomUUID();
        files.set(id, { id, name: input.fileName, contentType: input.contentType, sizeBytes: input.sizeBytes, ownerType: input.ownerType, dataUrl: null });
        return json({ fileAssetId: id, uploadUrl: `${UPLOAD_PATH}${id}`, requiredHeaders: {}, expiresAt: new Date(Date.now() + 86_400_000).toISOString() });
      },
    },
    { method: "POST", pattern: /^\/api\/v1\/files\/[^/]+\/finalize$/, handle: ({ url }) => json(dto(url.pathname.split("/").at(-2) ?? "")) },
    { method: "GET", pattern: /^\/api\/v1\/files\/[^/]+$/, handle: ({ url }) => json(dto(url.pathname.split("/").at(-1) ?? "")) },
  ];
}

/**
 * The bytes of an upload go to a presigned address with an XMLHttpRequest (for the progress bar). Here that address is
 * the mock's: the file is read into `files`. Every other request goes out as before.
 */
export function installMockUploads(files: MockFiles): void {
  const RealXhr = window.XMLHttpRequest;
  class MockUploadXhr extends RealXhr {
    #target: string | null = null;
    override open(method: string, url: string | URL, ...rest: [boolean?, string?, string?]) {
      const address = String(url);
      this.#target = address.startsWith(UPLOAD_PATH) ? address : null;
      if (this.#target === null) super.open(method, url, ...(rest as [boolean, string?, string?]));
    }
    override setRequestHeader(name: string, value: string) {
      if (this.#target === null) super.setRequestHeader(name, value);
    }
    override send(body?: Document | XMLHttpRequestBodyInit | null) {
      if (this.#target === null) {
        super.send(body);
        return;
      }
      const id = this.#target.slice(UPLOAD_PATH.length);
      const blob = body as Blob;
      const reader = new FileReader();
      reader.onload = () => {
        const file = files.get(id);
        if (file) file.dataUrl = String(reader.result);
        Object.defineProperty(this, "status", { value: 200, configurable: true });
        this.upload.dispatchEvent(new ProgressEvent("progress", { lengthComputable: true, loaded: blob.size, total: blob.size }));
        this.dispatchEvent(new ProgressEvent("load"));
      };
      reader.onerror = () => this.dispatchEvent(new ProgressEvent("error"));
      reader.readAsDataURL(blob);
    }
    override abort() {
      if (this.#target === null) super.abort();
    }
  }
  window.XMLHttpRequest = MockUploadXhr;
}
