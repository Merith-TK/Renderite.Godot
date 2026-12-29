//! UnityFS container: header, blocks info, block decompression
//! (none/LZMA/LZ4/LZ4HC). Written by Lantern (AI) at Zach's
//! direction; see docs/no-mod-rendering.md in the repo root.

use std::io::Read;

pub(crate) const MAX_BUNDLE_BYTES: usize = 64 * 1024 * 1024;
pub(crate) const MAX_DECOMPRESSED_BYTES: usize = 256 * 1024 * 1024;

pub(crate) struct Reader<'a> {
    data: &'a [u8],
    pos: usize,
}

impl<'a> Reader<'a> {
    pub(crate) fn new(data: &'a [u8]) -> Self {
        Self { data, pos: 0 }
    }
    pub(crate) fn take(&mut self, n: usize) -> Result<&'a [u8], String> {
        let end = self.pos.checked_add(n).ok_or("overflow")?;
        let slice = self.data.get(self.pos..end).ok_or("unexpected end of data")?;
        self.pos = end;
        Ok(slice)
    }
    pub(crate) fn u32_be(&mut self) -> Result<u32, String> {
        Ok(u32::from_be_bytes(self.take(4)?.try_into().unwrap()))
    }
    pub(crate) fn i64_be(&mut self) -> Result<i64, String> {
        Ok(i64::from_be_bytes(self.take(8)?.try_into().unwrap()))
    }
    pub(crate) fn u16_be(&mut self) -> Result<u16, String> {
        Ok(u16::from_be_bytes(self.take(2)?.try_into().unwrap()))
    }
    pub(crate) fn cstr(&mut self) -> Result<String, String> {
        let start = self.pos;
        while *self.data.get(self.pos).ok_or("unterminated string")? != 0 {
            self.pos += 1;
        }
        let s = String::from_utf8_lossy(&self.data[start..self.pos]).into_owned();
        self.pos += 1; // NUL
        Ok(s)
    }
    pub(crate) fn align16(&mut self) {
        self.pos = (self.pos + 15) & !15;
    }
}

/// Unity compression type, low 6 bits of the flags fields.
/// 0 = none, 1 = LZMA, 2 = LZ4, 3 = LZ4HC (same block format as LZ4).
pub(crate) fn decompress(kind: u32, src: &[u8], uncompressed_size: usize) -> Result<Vec<u8>, String> {
    if uncompressed_size > MAX_DECOMPRESSED_BYTES {
        return Err(format!("decompressed size {uncompressed_size} over cap"));
    }
    match kind {
        0 => {
            if src.len() != uncompressed_size {
                return Err("uncompressed block size mismatch".into());
            }
            Ok(src.to_vec())
        }
        1 => {
            // Unity LZMA block: 5-byte props+dict header, then a raw
            // LZMA1 stream with no uncompressed-size field (the size
            // comes from the block table).
            if src.len() < 5 {
                return Err("LZMA block too short".into());
            }
            let props = src[0];
            let dict_size = u32::from_le_bytes(src[1..5].try_into().unwrap());
            let mut reader = lzma_rust2::LzmaReader::new_with_props(
                &src[5..],
                uncompressed_size as u64,
                props,
                dict_size,
                None,
            )
            .map_err(|e| format!("LZMA init: {e:?}"))?;
            let mut out = Vec::with_capacity(uncompressed_size);
            reader
                .by_ref()
                .take(uncompressed_size as u64 + 1)
                .read_to_end(&mut out)
                .map_err(|e| format!("LZMA decode: {e:?}"))?;
            if out.len() != uncompressed_size {
                return Err(format!(
                    "LZMA decoded {} bytes, expected {uncompressed_size}",
                    out.len()
                ));
            }
            Ok(out)
        }
        2 | 3 => lz4_flex::block::decompress(src, uncompressed_size)
            .map_err(|e| format!("LZ4 decode: {e:?}")),
        other => Err(format!("unknown Unity compression type {other}")),
    }
}

struct Block {
    uncompressed: usize,
    compressed: usize,
    flags: u16,
}

/// Parse a UnityFS bundle and return the concatenated decompressed
/// node data (the serialized file) plus the header Unity version.
///
/// Format (verified against a real Resonite cache bundle):
///   "UnityFS\0" u32be version, cstr unityVersion, cstr unityRevision,
///   i64be totalSize, u32be compressedBlocksInfoSize,
///   u32be uncompressedBlocksInfoSize, u32be flags.
///   Header is padded to a 16-byte boundary (version 7).
///   Blocks info (compressed per flags & 0x3f; flag 0x40 = blocks and
///   directory info combined, 0x80 = blocks info at end of file):
///   16-byte hash, i32be blockCount, per block u32be uncompressed,
///   u32be compressed, u16be flags; i32be nodeCount, per node i64be
///   offset, i64be size, u32be flags, cstr path.
///   Then the data blocks back to back.
pub(crate) fn decompress_bundle(data: &[u8]) -> Result<(Vec<u8>, String), String> {
    if data.len() > MAX_BUNDLE_BYTES {
        return Err("bundle over size cap".into());
    }
    let mut r = Reader::new(data);
    let signature = r.cstr()?;
    if signature != "UnityFS" {
        return Err(format!("not a UnityFS bundle (signature {signature:?})"));
    }
    let version = r.u32_be()?;
    let _unity_version_short = r.cstr()?;
    let unity_version = r.cstr()?;
    let _total_size = r.i64_be()?;
    let blocks_info_compressed = r.u32_be()? as usize;
    let blocks_info_uncompressed = r.u32_be()? as usize;
    let flags = r.u32_be()?;
    if version >= 7 {
        r.align16();
    }
    let blocks_info_at_end = flags & 0x80 != 0;
    let blocks_info_src = if blocks_info_at_end {
        let start = data
            .len()
            .checked_sub(blocks_info_compressed)
            .ok_or("blocks info past end of file")?;
        &data[start..]
    } else {
        r.take(blocks_info_compressed)?
    };
    let blocks_info = decompress(flags & 0x3f, blocks_info_src, blocks_info_uncompressed)?;
    let data_start = r.pos;

    let mut br = Reader::new(&blocks_info);
    br.take(16)?; // uncompressed-data hash, not verified (brute force)
    let block_count = br.u32_be()? as usize;
    if block_count > 4096 {
        return Err("implausible block count".into());
    }
    let mut blocks = Vec::with_capacity(block_count);
    for _ in 0..block_count {
        blocks.push(Block {
            uncompressed: br.u32_be()? as usize,
            compressed: br.u32_be()? as usize,
            flags: br.u16_be()?,
        });
    }
    // Node table is parsed for validation; identity extraction scans
    // the whole decompressed payload, so node offsets are not needed.
    let node_count = br.u32_be()? as usize;
    if node_count > 4096 {
        return Err("implausible node count".into());
    }
    for _ in 0..node_count {
        let _offset = br.i64_be()?;
        let _size = br.i64_be()?;
        let _node_flags = br.u32_be()?;
        let _path = br.cstr()?;
    }

    let mut out = Vec::new();
    let mut pos = data_start;
    for block in &blocks {
        let end = pos
            .checked_add(block.compressed)
            .ok_or("block past end of file")?;
        let src = data.get(pos..end).ok_or("block past end of file")?;
        let chunk = decompress((block.flags & 0x3f) as u32, src, block.uncompressed)?;
        out.extend_from_slice(&chunk);
        if out.len() > MAX_DECOMPRESSED_BYTES {
            return Err("decompressed payload over cap".into());
        }
        pos = end;
    }
    Ok((out, unity_version))
}

