// The browser side of the prototype tool. The Vite side is "@trislabcompany/framework-ui-prototype/vite".
export { createBus, type Bus } from "./bus.js";
export { idAt, json, noContent, paged, problem, type Handler, type Page, type Route } from "./mock/http.js";
export { createMockFetch, installMockApi, type MockApiOptions } from "./mock/mockApi.js";
export { fileRoutes, installMockUploads, type MockFiles } from "./mock/files.js";
export { localized, shellRoutes, type LocalizedText, type MockNotification, type MockUser, type ShellOptions } from "./mock/shell.js";
export { BackLink, Chip, ChipPicker, Crumbs, Fact, FieldError, FormPage, FormSection, NativeSelect, SelectField, TextAreaField, TextField, Textarea, useTried, type Crumb } from "./kit/form.js";
export { ChoiceBar, DataList, DataRow, EmptyState, ListToolbar, Pager, RowAction, usePaged, type Option } from "./kit/list.js";
export { PrototypeKit, PROTOTYPE_TEXTS, type PageSizes, type PrototypeKitProps, type PrototypeTexts } from "./kit/context.js";
