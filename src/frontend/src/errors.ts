export const errorText = (error: unknown) => error instanceof Error ? error.message : '此操作未能完成。'
