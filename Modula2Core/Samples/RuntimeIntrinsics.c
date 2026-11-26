#include <stdio.h>
#include <stdint.h>
#include <stddef.h>
extern int rb_crypto_base64_decode(const char*,unsigned char*,size_t,size_t*);
extern int rb_crypto_base64_encode(const unsigned char*,size_t,char*,size_t);
extern int rb_crypto_hex_decode(const char*,unsigned char*,size_t,size_t*);
extern int rb_crypto_hex_encode(const unsigned char*,size_t,char*,size_t);
extern int rb_crypto_sha1(const unsigned char*,size_t,char*,size_t);
extern int rb_crypto_sha256(const unsigned char*,size_t,char*,size_t);
extern int rb_json_encode_string(const char*,char*,size_t);
extern int rb_json_get_boolean(const char*,const char*,int*);
extern int rb_json_get_number(const char*,const char*,double*);
extern int rb_json_get_string(const char*,const char*,char*,size_t);
extern int rb_json_read_file(const char*,char*,size_t);
extern int rb_json_write_file(const char*,const char*);
extern int rb_json_write_string_file(const char*,const char*,const char*);
extern uint32_t rb_crypto_crc32(const unsigned char*,size_t);

typedef char m2_textbuffer[512];
typedef char m2_shortbuffer[128];
typedef char m2_cryptobuffer[256];
typedef char m2_digestbuffer[65];

m2_textbuffer m2_document;
m2_shortbuffer m2_name;
m2_cryptobuffer m2_encoded;
m2_cryptobuffer m2_decoded;
m2_digestbuffer m2_digest1;
m2_digestbuffer m2_digest256;
int32_t m2_status;
int32_t m2_decodedlength;
int32_t m2_enabled;
double m2_amount;
uint32_t m2_checksum;

double m2_json_value_1;
int m2_json_status_1;
int m2_json_value_2;
int m2_json_status_2;
size_t m2_crypto_size_3;
int m2_crypto_status_3;
size_t m2_crypto_size_4;
int m2_crypto_status_4;

int main(void)
{
    m2_status = rb_json_read_file("sample.json",(char*)m2_document,(size_t)(512));
    m2_status = rb_json_get_string((const char*)m2_document,"text",(char*)m2_name,(size_t)(128));
    m2_status = ((m2_json_status_1 = 0), (m2_json_value_1 = 0), (m2_json_status_1 = rb_json_get_number((const char*)m2_document,"amount",&m2_json_value_1)), (m2_amount = (double)m2_json_value_1), m2_json_status_1);
    m2_status = ((m2_json_status_2 = 0), (m2_json_value_2 = 0), (m2_json_status_2 = rb_json_get_boolean((const char*)m2_document,"enabled",&m2_json_value_2)), (m2_enabled = (int32_t)m2_json_value_2), m2_json_status_2);
    m2_status = rb_json_encode_string((const char*)m2_name,(char*)m2_encoded,(size_t)(256));
    m2_status = rb_json_write_file("sample-copy.json",(const char*)m2_document);
    m2_status = rb_json_write_string_file("sample-value.json","text",(const char*)m2_name);
    m2_status = rb_crypto_sha1((const unsigned char*)m2_name,(size_t)(4),(char*)m2_digest1,(size_t)(65));
    m2_status = rb_crypto_sha256((const unsigned char*)m2_name,(size_t)(4),(char*)m2_digest256,(size_t)(65));
    m2_status = rb_crypto_base64_encode((const unsigned char*)m2_name,(size_t)(4),(char*)m2_encoded,(size_t)(256));
    m2_status = ((m2_crypto_size_3 = 0), (m2_crypto_status_3 = rb_crypto_base64_decode((const char*)m2_encoded,(unsigned char*)((char*)m2_decoded),(size_t)(256),&m2_crypto_size_3)), (m2_decodedlength = (int32_t)m2_crypto_size_3), m2_crypto_status_3);
    m2_status = rb_crypto_hex_encode((const unsigned char*)m2_name,(size_t)(4),(char*)m2_encoded,(size_t)(256));
    m2_status = ((m2_crypto_size_4 = 0), (m2_crypto_status_4 = rb_crypto_hex_decode((const char*)m2_encoded,(unsigned char*)((char*)m2_decoded),(size_t)(256),&m2_crypto_size_4)), (m2_decodedlength = (int32_t)m2_crypto_size_4), m2_crypto_status_4);
    m2_checksum = rb_crypto_crc32((const unsigned char*)m2_name,(size_t)(4));
    (void)printf("%s", "runtime intrinsics exercised");
    (void)printf("\n");
    return 0;
}
