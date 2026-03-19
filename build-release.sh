#!/bin/zsh

PROJECT_NAME="KeepSoundbarAwake"
PROJECT_FILE="${PROJECT_NAME}/${PROJECT_NAME}.csproj"
RELEASE_DIR_ROOT="dist"
VERSION="v0.4"

BASS_NATIVE_MAC="KeepSoundbarAwake/libbass.dylib"
BASS_NATIVE_WIN_X64="KeepSoundbarAwake/bass_x64.dll"
BASS_NATIVE_WIN_X86="KeepSoundbarAwake/bass_x86.dll"
BASS_NATIVE_LINUX_X64="KeepSoundbarAwake/libbass_x86_64.so"
BASS_NATIVE_LINUX_ARM64="KeepSoundbarAwake/libbass_aarch64.so"

RIDS=(
    "win-x64"
    "osx-x64"
    "osx-arm64"
    "linux-x64"
    "linux-arm64"
)

echo "--- Starting Release Build for ${PROJECT_NAME} (Version: ${VERSION}) ---"

echo "1. Cleaning local build artifacts..."
rm -rf "bin/Release"
rm -rf "${RELEASE_DIR_ROOT}/${VERSION}"
mkdir -p "${RELEASE_DIR_ROOT}/${VERSION}"
echo "Cleanup complete."

for RID in "${RIDS[@]}"; do
    echo "--- Building and Packaging for RID: ${RID} ---"
    
    ASSEMBLE_DIR="${RELEASE_DIR_ROOT}/_assemble_${RID}"
    rm -rf "${ASSEMBLE_DIR}"
    mkdir -p "${ASSEMBLE_DIR}"

    PUBLISHED_EXECUTABLE_NAME="${PROJECT_NAME}"
    NATIVE_LIBRARY_TO_COPY=""
    FINAL_ZIP_NAME="${PROJECT_NAME}-${RID}"
    TARGET_FRAMEWORK="net9.0"

    case "${RID}" in
        "win-x64"|"win-x86"|"win-arm64")
            PUBLISHED_EXECUTABLE_NAME="${PROJECT_NAME}.exe"
            TARGET_FRAMEWORK="net9.0-windows"
            if [[ "${RID}" == "win-x86" ]]; then
                NATIVE_LIBRARY_TO_COPY="${BASS_NATIVE_WIN_X86}"
            else
                NATIVE_LIBRARY_TO_COPY="${BASS_NATIVE_WIN_X64}"
            fi
            ;;
        "osx-x64"|"osx-arm64")
            NATIVE_LIBRARY_TO_COPY="${BASS_NATIVE_MAC}"
            ;;
        "linux-x64")
            NATIVE_LIBRARY_TO_COPY="${BASS_NATIVE_LINUX_X64}"
            ;;
        "linux-arm64")
            NATIVE_LIBRARY_TO_COPY="${BASS_NATIVE_LINUX_ARM64}"
            ;;
        *)
            echo "Warning: Unrecognized RID ${RID}. Skipping native library copy."
            ;;
    esac

    dotnet publish "${PROJECT_FILE}" -c Release -f "${TARGET_FRAMEWORK}" -r "${RID}" --self-contained true /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true -o "${ASSEMBLE_DIR}"

    if [ $? -ne 0 ]; then
        echo "Error: Publish failed for ${RID}. Aborting."
        exit 1
    fi

    if [[ -n "${NATIVE_LIBRARY_TO_COPY}" && -f "${NATIVE_LIBRARY_TO_COPY}" ]]; then
        echo "Copying native library: ${NATIVE_LIBRARY_TO_COPY} to ${ASSEMBLE_DIR}"
        cp "${NATIVE_LIBRARY_TO_COPY}" "${ASSEMBLE_DIR}/"
    else
        echo "Warning: Native library ${NATIVE_LIBRARY_TO_COPY} not found or not specified for RID ${RID}. Might cause runtime errors."
    fi

    if [[ "${RID}" == "osx-x64" || "${RID}" == "osx-arm64" ]]; then
        echo "Applying xattr cleanup for macOS binary and dylib in ${ASSEMBLE_DIR}"
        xattr -d com.apple.quarantine "${ASSEMBLE_DIR}/${PUBLISHED_EXECUTABLE_NAME}" 2>/dev/null || true
        xattr -d com.apple.quarantine "${ASSEMBLE_DIR}/libbass.dylib" 2>/dev/null || true
    fi

    echo "Creating zip archive for ${RID}..."
    mkdir -p "$(dirname "${RELEASE_DIR_ROOT}/${VERSION}/${FINAL_ZIP_NAME}")"
    cd "${ASSEMBLE_DIR}" 
    zip -r "${FINAL_ZIP_NAME}.zip" ./*
    
    if [ $? -eq 0 ]; then
        echo "Successfully packaged ${FINAL_ZIP_NAME}"
    else
        echo "Error: Failed to create zip archive for ${RID}. Aborting."
        exit 1
    fi

    cp "${FINAL_ZIP_NAME}.zip" "../../${RELEASE_DIR_ROOT}/${VERSION}/"
    cd ../..

    rm -rf "${ASSEMBLE_DIR}"

done

echo "--- All builds and packages complete! ---"
echo "Release assets prepared in: ${RELEASE_DIR_ROOT}/${VERSION}/"
echo "You can now draft a new release on GitHub and upload these ZIP files."
echo "Consider creating a Git tag: git tag -a ${VERSION} -m \"Release ${VERSION}\" && git push --tags"
