#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
: "${EXPO_TOKEN:?Configure EXPO_TOKEN in the GitHub environment}"
case "${ACTION:-}" in
  preview)
    # Candidates must use the same public settings as the eventual Play release.
    # eas update does not inherit the build profile's env object.
    for key in EXPO_PUBLIC_GOOGLE_WEB_CLIENT_ID EXPO_PUBLIC_GOOGLE_ANDROID_CLIENT_ID; do
      value=$(jq -er --arg key "$key" '.build.production.env[$key]' eas.json)
      export "$key=$value"
    done
    exec eas update --platform android --channel preview --environment production \
      --message "Land OG candidate ${GITHUB_SHA:?}" --non-interactive
    ;;
  promote) source_branch=preview ;;
  rollback) source_branch=production ;;
  *) echo 'Unknown release action' >&2; exit 1 ;;
esac

if [[ ${CONFIRMATION:-} != PRODUCTION || ! ${UPDATE_GROUP:-} =~ ^[[:xdigit:]]{8}(-[[:xdigit:]]{4}){3}-[[:xdigit:]]{12}$ ]]; then
  echo 'Provide the exact update group ID and type PRODUCTION.' >&2
  exit 1
fi

# Reject individual update IDs, unrelated branches and rollback directives.
eas update:view "$UPDATE_GROUP" --json |
  jq -e --arg id "$UPDATE_GROUP" --arg branch "$source_branch" '
    any(.[]; .group == $id and .branch == $branch and .platform == "android"
      and .runtimeVersion and (.isRollBackToEmbedded | not))' >/dev/null ||
  { echo "Expected an Android update group on $source_branch." >&2; exit 1; }

exec eas update:republish --group "$UPDATE_GROUP" --destination-channel production \
  --platform android --message "Land OG $ACTION $UPDATE_GROUP" --non-interactive
