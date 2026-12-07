#!/bin/sh
set -eu

test -s /run/secrets/ssh_password
cat /run/secrets/ssh_password
