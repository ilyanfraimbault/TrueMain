import { createDiskCache, type DiskCache } from './disk-cache'

// The processed images, kept on a volume across deploys: `server/handlers/ipx-cached.ts`.
// Far above what a few patches of icons and banners need, and the oldest patch goes
// first. The disk is shared with everything else on the host.
const MAX_BYTES = 512 * 1024 * 1024
const MAX_AGE_MS = 45 * 24 * 60 * 60 * 1000

export interface ImageHeader {
  contentType?: string
  etag?: string
  lastModified?: string
}

let disk: DiskCache<ImageHeader> | null | undefined

/** This worker's handle on the shared image directory, or null when none is configured. */
export function getIpxDiskCache(): DiskCache<ImageHeader> | null {
  if (disk === undefined) {
    const dir = useRuntimeConfig().ipxCacheDir
    disk = dir ? createDiskCache<ImageHeader>({ dir, maxBytes: MAX_BYTES, maxAgeMs: MAX_AGE_MS }) : null
  }
  return disk
}
