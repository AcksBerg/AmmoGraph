#!/usr/bin/env bash

product_version=$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' "$project/../Directory.Build.props")
[[ $product_version =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]

write_product_version() {
    printf 'namespace AmmoGraph.Client { internal static class ProductVersion { internal const string Value = "%s"; internal const string LoaderValue = "%s"; } }\n' \
        "$product_version" "${product_version%%-*}"
}
