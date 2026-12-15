//! The fallback for a GPU without a video processor: each frame copied to a
//! staging texture and converted to NV12 on the CPU.

use windows::core::Result;
use windows::Win32::Graphics::Direct3D11::*;
use windows::Win32::Graphics::Dxgi::Common::{DXGI_FORMAT_B8G8R8A8_UNORM, DXGI_SAMPLE_DESC};
use windows::Win32::Media::MediaFoundation::*;

use super::Gpu;

pub struct CpuConverter {
    output: (u32, u32),
    staging: Option<(ID3D11Texture2D, (u32, u32))>,
}

// SAFETY: used under the recorder's lock only, like `Converter`.
unsafe impl Send for CpuConverter {}

impl CpuConverter {
    pub(super) fn new(output: (u32, u32)) -> Self {
        Self {
            output,
            staging: None,
        }
    }

    fn staging(&mut self, gpu: &Gpu, size: (u32, u32)) -> Result<ID3D11Texture2D> {
        if let Some((texture, current)) = &self.staging {
            if *current == size {
                return Ok(texture.clone());
            }
        }
        let mut texture = None;
        // SAFETY: plain resource creation on the shared device.
        unsafe {
            gpu.device.CreateTexture2D(
                &D3D11_TEXTURE2D_DESC {
                    Width: size.0,
                    Height: size.1,
                    MipLevels: 1,
                    ArraySize: 1,
                    Format: DXGI_FORMAT_B8G8R8A8_UNORM,
                    SampleDesc: DXGI_SAMPLE_DESC {
                        Count: 1,
                        Quality: 0,
                    },
                    Usage: D3D11_USAGE_STAGING,
                    BindFlags: 0,
                    CPUAccessFlags: D3D11_CPU_ACCESS_READ.0 as u32,
                    MiscFlags: 0,
                },
                None,
                Some(&mut texture),
            )?;
        }
        let texture = texture.expect("CreateTexture2D returned a texture");
        self.staging = Some((texture.clone(), size));
        Ok(texture)
    }

    pub(super) fn sample(
        &mut self,
        gpu: &Gpu,
        frame: &ID3D11Texture2D,
        size: (u32, u32),
    ) -> Result<IMFSample> {
        let staging = self.staging(gpu, size)?;
        let length = crate::nv12::len(self.output);
        // SAFETY: the staging texture is mapped while it is read and the
        // buffer locked while it is written; both sized for it.
        unsafe {
            gpu.context.CopySubresourceRegion(
                &staging,
                0,
                0,
                0,
                0,
                frame,
                0,
                Some(&D3D11_BOX {
                    left: 0,
                    top: 0,
                    front: 0,
                    right: size.0,
                    bottom: size.1,
                    back: 1,
                }),
            );
            let buffer = MFCreateMemoryBuffer(length as u32)?;
            let mut data = std::ptr::null_mut();
            buffer.Lock(&mut data, None, None)?;
            let out = std::slice::from_raw_parts_mut(data, length);
            let mut mapped = D3D11_MAPPED_SUBRESOURCE::default();
            let read = gpu
                .context
                .Map(&staging, 0, D3D11_MAP_READ, 0, Some(&mut mapped));
            if read.is_ok() {
                let pitch = mapped.RowPitch as usize;
                let source =
                    std::slice::from_raw_parts(mapped.pData as *const u8, pitch * size.1 as usize);
                crate::nv12::convert(source, pitch, size, out, self.output);
                gpu.context.Unmap(&staging, 0);
            }
            buffer.Unlock()?;
            read?;
            buffer.SetCurrentLength(length as u32)?;
            let sample = MFCreateSample()?;
            sample.AddBuffer(&buffer)?;
            Ok(sample)
        }
    }
}
