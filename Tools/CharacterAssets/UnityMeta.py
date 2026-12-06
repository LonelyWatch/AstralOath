"""Match the empty TextureImporter values written by Unity 2022.3."""

import re


_EMPTY_TEXTURE_VALUE = re.compile(
    r"(?m)^(    indices:|  (?:mipmapLimitGroupName|userData|assetBundleName|assetBundleVariant):)(?=\r?$)"
)


def native_texture_meta(text: str) -> str:
    return _EMPTY_TEXTURE_VALUE.sub(r"\1 ", text)
