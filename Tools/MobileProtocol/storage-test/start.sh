#!/bin/bash
# The own-storage test servers on a Linux test machine (<host> below), for the unit tests' live part and the E2E cases (PR30):
#   WebDAV  http://<host>:8780/dav/             users tl-pc / tl-pc-test-pass, tl-phone / tl-phone-test-pass (WsgiDAV)
#   S3      http://<host>:8781                 tladmin / tladmin-test-secret, bucket tl-inbox, path style (MinIO)
#   phone   http://<host>:8783                 the stand-in phone (phone_standin.py serve): reference.py as the phone
#   busy    http://<host>:8784/dav/             the WebDAV through busy_proxy.py: told to, it answers 503 (PR33)
#           (and the other faults its doc lists: remote documents, docs/remote-tree-design.md §6)
#   s3busy  the same host, port 8785: MinIO through busy_proxy.py --keep-host (the same faults on S3)
# Test accounts only, reachable on the LAN; nothing here is a real account.
#
#   Tools/MobileProtocol/storage-test/start.sh install   # here: copy to $STORAGE_TEST_SSH and start
#   ~/tl-webdav-test/start.sh                            # on the test machine: (re)start all three
#
# The first set-up (2026-12-04): python3 -m venv venv; venv/bin/pip install wsgidav cheroot cryptography argon2-cffi;
# MinIO built from source (its binaries and images are no longer published): Go 1.25 in ./go,
# GOPROXY=https://goproxy.cn,direct GOBIN=$PWD/bin ./go/bin/go install github.com/minio/minio@latest.
set -e
if [ "$1" = install ]; then
  host=${STORAGE_TEST_SSH:?set STORAGE_TEST_SSH to the test machine (ssh name)}
  here=$(cd "$(dirname "$0")" && pwd)
  ssh "$host" 'mkdir -p ~/tl-webdav-test/mp'
  scp -q "$here/wsgidav.yaml" "$here/start.sh" "$here/busy_proxy.py" "$host":tl-webdav-test/
  scp -q "$here/../reference.py" "$here/../phone_standin.py" "$host":tl-webdav-test/mp/
  ssh "$host" 'bash ~/tl-webdav-test/start.sh'
  exit
fi
cd ~/tl-webdav-test
mkdir -p data/webdav data/minio logs
for name in wsgidav minio standin busy s3busy; do
  [ -f logs/$name.pid ] && kill "$(cat logs/$name.pid)" 2>/dev/null || true
done
sleep 1
nohup venv/bin/wsgidav --config wsgidav.yaml > logs/wsgidav.log 2>&1 & echo $! > logs/wsgidav.pid
MINIO_ROOT_USER=tladmin MINIO_ROOT_PASSWORD=tladmin-test-secret nohup bin/minio server data/minio --address :8781 \
  --console-address :8782 > logs/minio.log 2>&1 & echo $! > logs/minio.pid
nohup venv/bin/python -I mp/phone_standin.py serve --port 8783 --state data/standin.json > logs/standin.log 2>&1 & echo $! > logs/standin.pid
nohup python3 -I busy_proxy.py --port 8784 --target 127.0.0.1:8780 > logs/busy.log 2>&1 & echo $! > logs/busy.pid
nohup python3 -I busy_proxy.py --port 8785 --target 127.0.0.1:8781 --keep-host > logs/s3busy.log 2>&1 & echo $! > logs/s3busy.pid
sleep 3
venv/bin/python -I mp/phone_standin.py make-bucket --url http://127.0.0.1:8781 --akid tladmin --secret tladmin-test-secret --bucket tl-inbox
curl -s -o /dev/null -w "webdav %{http_code}\n" -u tl-pc:tl-pc-test-pass -X PROPFIND -H "Depth: 0" http://127.0.0.1:8780/dav/
curl -s -o /dev/null -w "minio %{http_code}\n" http://127.0.0.1:8781/minio/health/live
curl -s -o /dev/null -w "phone stand-in %{http_code}\n" http://127.0.0.1:8783/health
curl -s -o /dev/null -w "busy proxy %{http_code}\n" -u tl-pc:tl-pc-test-pass -X PROPFIND -H "Depth: 0" http://127.0.0.1:8784/dav/
curl -s -o /dev/null -w "s3 busy proxy %{http_code}\n" http://127.0.0.1:8785/minio/health/live
