/** Bỏ dấu và chữ hoa để so chữ tiếng Việt: "Trần Đức Kiên" → "tran duc kien". */
export const foldText = (s: string) =>
  s.normalize('NFD').replace(/\p{M}/gu, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase();

/** Chữ có chứa từ khóa không, bỏ qua dấu và hoa thường: gõ "kien" khớp "Kiên". */
export const matchesText = (text: string | null | undefined, query: string) =>
  !!text && foldText(text).includes(foldText(query.trim()));

/** filterOption cho Select có showSearch: lọc theo nhãn, bỏ qua dấu và hoa thường. */
export const filterByLabel = (input: string, option?: { label?: unknown }) =>
  typeof option?.label === 'string' && matchesText(option.label, input);
