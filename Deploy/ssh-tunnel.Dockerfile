FROM alpine:3.22

RUN apk add --no-cache openssh-client netcat-openbsd

COPY ssh-askpass.sh /usr/local/bin/ssh-askpass
RUN chmod 755 /usr/local/bin/ssh-askpass

ENV SSH_ASKPASS=/usr/local/bin/ssh-askpass \
    SSH_ASKPASS_REQUIRE=force \
    DISPLAY=:0

ENTRYPOINT ["ssh"]
